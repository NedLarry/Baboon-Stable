using Application.Common.Loans;
using Application.Emails;
using Domain.Enums;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

namespace StrategicBaboon.Background.Jobs;

/// <summary>
/// Sweeps hourly for loans past their payback date: accrues the late charge, blacklists the
/// borrower, and freezes the final settlement figure once the accrual window closes.
/// </summary>
/// <remarks>
/// One job rather than three. All three behaviours key off the same query - loans that are
/// outstanding and past due - so splitting them would mean three passes over the same rows,
/// three chances to disagree about what "overdue" means, and a race where a loan is blacklisted
/// by one job while another is still charging it.
/// <para>
/// Every step is idempotent against the row it writes, because an hourly job must be able to run
/// twenty-four times a day without charging twenty-four days of interest:
/// <list type="bullet">
/// <item>accrual is keyed on <c>LastOverdueAccrualOn</c>, so it charges once per working day;</item>
/// <item>blacklisting checks for an existing active entry;</item>
/// <item>each notice stamps its own column.</item>
/// </list>
/// </para>
/// </remarks>
public class OverdueLoanJob : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private const int BatchSize = 100;

    private readonly IServiceScopeFactory _serviceScopeFactory;

    public OverdueLoanJob(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        try
        {
            do
            {
                try
                {
                    await SweepAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Log.Error(ex, "Error running {Job}", nameof(OverdueLoanJob));
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            Log.Information("{Job} stopping", nameof(OverdueLoanJob));
        }
    }

    private async Task SweepAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emailManager = scope.ServiceProvider.GetRequiredService<IEmailManager>();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<LoanScheduleOptions>>().Value;

        var now = DateTime.UtcNow;

        var overdue = await context.LoanRequests
            .Include(l => l.User)
            .Where(l => (l.Status == LoanApprovalStatus.Disbursed || l.Status == LoanApprovalStatus.PendingRepayment)
                        && l.PaybackDate < now)
            .OrderBy(l => l.PaybackDate)
            .Take(BatchSize)
            .ToListAsync(stoppingToken);

        if (overdue.Count == 0)
        {
            return;
        }

        var accrued = 0;
        var blacklisted = 0;
        var frozen = 0;

        foreach (var loan in overdue)
        {
            stoppingToken.ThrowIfCancellationRequested();

            var daysOverdue = OverdueCalculator.DaysOverdue(loan.PaybackDate, now);

            if (AccrueCharge(loan, options, now))
            {
                accrued++;
            }

            var justFrozen = FreezeFinalAmount(loan, options, now);
            if (justFrozen)
            {
                frozen++;
            }

            var justBlacklisted = await BlacklistAsync(context, loan, daysOverdue, options, now, stoppingToken);
            if (justBlacklisted)
            {
                blacklisted++;
            }

            await context.SaveChangesAsync(stoppingToken);

            await NotifyAsync(context, emailManager, loan, options, daysOverdue, justBlacklisted, justFrozen, now, stoppingToken);
        }

        Log.Information("{Job}: {Overdue} overdue loan(s) - {Accrued} charged, {Blacklisted} blacklisted, {Frozen} final amount(s) set",
            nameof(OverdueLoanJob), overdue.Count, accrued, blacklisted, frozen);
    }

    /// <summary>
    /// Charges one working day of compounding, at most once per calendar day.
    /// </summary>
    private static bool AccrueCharge(LoanRequest loan, LoanScheduleOptions options, DateTime now)
    {
        if (loan.FinalAmountToPay is not null)
        {
            return false;
        }

        // Derived from working days actually elapsed, not incremented once per pass. Incrementing
        // would under-charge after any downtime: a job that misses three days would charge one day
        // and quietly forgive the rest. Deriving it also makes the pass idempotent for free - two
        // runs in the same hour compute the same number.
        var elapsed = Math.Min(
            options.OverdueAccrualWorkingDays,
            OverdueCalculator.WorkingDaysBetween(loan.PaybackDate, now));

        if (elapsed <= loan.OverdueAccrualDays)
        {
            return false;
        }

        loan.OverdueAccrualDays = elapsed;
        loan.LastOverdueAccrualOn = now.Date;

        // Recomputed from the agreed repayment rather than added to incrementally, so a repeated
        // pass cannot compound on top of its own output.
        loan.OverdueCharge = OverdueCalculator.AccruedCharge(
            loan.AmountToPayBack, options.DailyRate, loan.OverdueAccrualDays);

        loan.Status = LoanApprovalStatus.PendingRepayment;
        loan.ModifiedAt = now;

        return true;
    }

    /// <summary>
    /// Freezes the balance once the window has run, so the debt stops growing and the borrower
    /// has one number to settle against.
    /// </summary>
    private static bool FreezeFinalAmount(LoanRequest loan, LoanScheduleOptions options, DateTime now)
    {
        if (loan.FinalAmountToPay is not null || loan.OverdueAccrualDays < options.OverdueAccrualWorkingDays)
        {
            return false;
        }

        loan.FinalAmountToPay = loan.AmountToPayBack + loan.OverdueCharge;
        loan.FinalAmountSetAt = now;
        loan.ModifiedAt = now;

        Log.Information("Loan {LoanId} final amount frozen at {Final} after {Days} working days",
            loan.Id, loan.FinalAmountToPay, loan.OverdueAccrualDays);

        return true;
    }

    private static async Task<bool> BlacklistAsync(
        ApplicationDbContext context, LoanRequest loan, int daysOverdue,
        LoanScheduleOptions options, DateTime now, CancellationToken stoppingToken)
    {
        if (daysOverdue < options.BlacklistAfterDaysOverdue || loan.User is null)
        {
            return false;
        }

        // Already barred for this loan - nothing to add.
        var alreadyEntered = await context.BlacklistEntries
            .AnyAsync(b => b.UserId == loan.UserId && b.LoanRequestId == loan.Id && b.LiftedAt == null, stoppingToken);

        if (alreadyEntered)
        {
            return false;
        }

        context.BlacklistEntries.Add(new BlacklistEntry
        {
            UserId = loan.UserId,
            UserEmail = loan.User.Email,
            LoanRequestId = loan.Id,
            AmountOutstanding = loan.OutstandingAmount,
            DaysOverdue = daysOverdue,
            Reason = $"Overdue repayment: loan #{loan.Id} passed its payback date of " +
                     $"{loan.PaybackDate:d MMMM yyyy} by {daysOverdue} day(s) with " +
                     $"{loan.OutstandingAmount:N2} outstanding.",
            CreatedAt = now,
            ModifiedAt = now,
        });

        // The flag is what every eligibility check reads; the entry above is why.
        loan.User.IsBlacklisted = true;

        Log.Warning("Blacklisted {Email} - loan {LoanId} is {Days} day(s) overdue with {Amount} outstanding",
            loan.User.Email, loan.Id, daysOverdue, loan.OutstandingAmount);

        return true;
    }

    /// <summary>
    /// Sends whichever notice this pass earned. The final-amount notice wins where both apply -
    /// it carries the settlement figure, which supersedes the general overdue warning.
    /// </summary>
    private static async Task NotifyAsync(
        ApplicationDbContext context, IEmailManager emailManager, LoanRequest loan,
        LoanScheduleOptions options, int daysOverdue, bool justBlacklisted, bool justFrozen,
        DateTime now, CancellationToken stoppingToken)
    {
        var sendFinal = justFrozen && loan.FinalAmountNoticeSentAt is null;
        var sendOverdue = !sendFinal && justBlacklisted && loan.OverdueNoticeSentAt is null;

        if (loan.User is null || (!sendFinal && !sendOverdue))
        {
            return;
        }

        var wallet = await context.Wallets
            .Include(w => w.WalletAccount)
            .FirstOrDefaultAsync(w => w.UserId == loan.UserId, stoppingToken);

        var model = new LoanNoticeModel
        {
            Loan = loan,
            Wallet = wallet,
            Options = options,
            DaysOverdue = daysOverdue,
        };

        // Stamped before sending, for the same reason as the due reminders: a broken mail server
        // must not turn into an hourly barrage once it comes back.
        if (sendFinal)
        {
            loan.FinalAmountNoticeSentAt = now;
        }
        else
        {
            loan.OverdueNoticeSentAt = now;
        }

        await context.SaveChangesAsync(stoppingToken);

        try
        {
            if (sendFinal)
            {
                await emailManager.SendLoanFinalAmountNotice(loan.User, model);
            }
            else
            {
                await emailManager.SendLoanOverdueNotice(loan.User, model);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Could not send the overdue notice for loan {LoanId}", loan.Id);
        }
    }
}
