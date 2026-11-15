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
/// Reminds borrowers that a loan is coming due, at seven days, three days and 24 hours out.
/// </summary>
/// <remarks>
/// Runs hourly. The interval is set by the tightest tier, which is now 24 hours - an hour of
/// slack on a day's notice is immaterial. It was fifteen minutes when the final tier was two
/// hours, where an hour late would have been most of the notice gone.
/// <para>
/// Each tier stamps its own column on the loan, so a pass that runs ninety-six times a day sends
/// each reminder once. That idempotency lives in the data rather than in the job's memory, so a
/// restart does not re-send everything.
/// </para>
/// </remarks>
public class LoanDueNotificationJob : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>Cap per pass, so a backlog is worked through rather than sent as one burst.</summary>
    private const int BatchSize = 100;

    private readonly IServiceScopeFactory _serviceScopeFactory;

    public LoanDueNotificationJob(IServiceScopeFactory serviceScopeFactory)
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
                    await SendDueRemindersAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Log.Error(ex, "Error running {Job}", nameof(LoanDueNotificationJob));
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            Log.Information("{Job} stopping", nameof(LoanDueNotificationJob));
        }
    }

    private async Task SendDueRemindersAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emailManager = scope.ServiceProvider.GetRequiredService<IEmailManager>();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<LoanScheduleOptions>>().Value;

        var now = DateTime.UtcNow;

        // Only loans still carrying a balance and still ahead of their date. Anything already
        // past due belongs to the overdue job, not this one.
        var upcoming = await context.LoanRequests
            .Include(l => l.User)
            .Where(l => (l.Status == LoanApprovalStatus.Disbursed || l.Status == LoanApprovalStatus.PendingRepayment)
                        && l.PaybackDate > now)
            .OrderBy(l => l.PaybackDate)
            .Take(BatchSize)
            .ToListAsync(stoppingToken);

        var sent = 0;

        foreach (var loan in upcoming)
        {
            stoppingToken.ThrowIfCancellationRequested();

            var tier = OverdueCalculator.TierFor(loan.PaybackDate, now, options);

            if (tier == DueReminderTier.None || AlreadySent(loan, tier))
            {
                continue;
            }

            if (loan.User is null)
            {
                Log.Warning("Loan {LoanId} has no borrower attached; skipping its reminder", loan.Id);
                continue;
            }

            var wallet = await context.Wallets
                .Include(w => w.WalletAccount)
                .FirstOrDefaultAsync(w => w.UserId == loan.UserId, stoppingToken);

            // Stamped before sending. If SMTP throws, the reminder is lost rather than retried
            // every fifteen minutes forever - one missed nudge beats mailing someone all day.
            Stamp(loan, tier, now);
            await context.SaveChangesAsync(stoppingToken);

            try
            {
                await emailManager.SendLoanDueReminder(loan.User, new LoanNoticeModel
                {
                    Loan = loan,
                    Wallet = wallet,
                    Options = options,
                    Tier = tier,
                });

                sent++;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Could not send the {Tier} reminder for loan {LoanId}", tier, loan.Id);
            }
        }

        if (sent > 0)
        {
            Log.Information("{Job}: {Sent} due reminder(s) sent from {Considered} upcoming loan(s)",
                nameof(LoanDueNotificationJob), sent, upcoming.Count);
        }
    }

    private static bool AlreadySent(LoanRequest loan, DueReminderTier tier) => tier switch
    {
        DueReminderTier.SevenDays => loan.SevenDayNoticeSentAt is not null,
        DueReminderTier.ThreeDays => loan.ThreeDayNoticeSentAt is not null,
        DueReminderTier.TwentyFourHours => loan.TwentyFourHourNoticeSentAt is not null,
        _ => true,
    };

    private static void Stamp(LoanRequest loan, DueReminderTier tier, DateTime now)
    {
        switch (tier)
        {
            case DueReminderTier.SevenDays: loan.SevenDayNoticeSentAt = now; break;
            case DueReminderTier.ThreeDays: loan.ThreeDayNoticeSentAt = now; break;
            case DueReminderTier.TwentyFourHours: loan.TwentyFourHourNoticeSentAt = now; break;
        }

        loan.ModifiedAt = now;
    }
}
