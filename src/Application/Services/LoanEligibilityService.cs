using Domain.Dtos;
using Domain.Enums;
using Domain.Permissions;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Application.Services
{
    public interface ILoanEligibilityService
    {
        Task<LoanEligibilityDto> EvaluateAsync(ApplicationUser user, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Decides whether a borrower may open another loan request.
    /// </summary>
    /// <remarks>
    /// The rules here are deliberately simple and local - they read the loans this platform
    /// already holds. The credit score is a stand-in: it is derived from settled-versus-late
    /// history rather than a bureau, so it is a placeholder to swap for a real check without
    /// the callers changing. Everything else (one loan at a time, no arrears, verified email,
    /// wallet present, not blacklisted) is a real rule and is enforced on write as well as read.
    /// </remarks>
    public class LoanEligibilityService : ILoanEligibilityService
    {
        private readonly ITransactionPinService _pinService;

        /// <summary>Ceiling for a first-time borrower, in naira.</summary>
        private const decimal BaseLimit = 100_000m;

        /// <summary>Ceiling once the borrower has a clean settled history.</summary>
        private const decimal MaximumLimit = 1_000_000m;

        private const int BaseScore = 550;

        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly UserManager<ApplicationUser> _userManager;

        public LoanEligibilityService(
            IUnitOfworkRepository unitOfWork,
            ITransactionPinService pinService,
            UserManager<ApplicationUser> userManager)
        {
            _unitOfWork = unitOfWork;
            _pinService = pinService;
            _userManager = userManager;
        }

        public async Task<LoanEligibilityDto> EvaluateAsync(ApplicationUser user, CancellationToken cancellationToken = default)
        {
            var loans = await _unitOfWork.LoanRequestRepository
                .GetForBorrower(user.Id)
                .ToListAsync(cancellationToken);

            var outstanding = loans.Where(l => l.Status.IsOutstanding()).ToList();
            var openRequests = loans.Count(l => l.Status is LoanApprovalStatus.Initiated or LoanApprovalStatus.Approved);
            var settled = loans.Count(l => l.Status == LoanApprovalStatus.Repaid);
            var overdue = outstanding.Count(l => l.PaybackDate.Date < DateTime.UtcNow.Date);

            var result = new LoanEligibilityDto
            {
                OutstandingLoanCount = outstanding.Count,
                OutstandingAmount = outstanding.Sum(l => l.OutstandingAmount),
                CreditScore = Score(settled, overdue),
            };

            result.CreditRating = Rating(result.CreditScore);
            result.MaximumAmount = Limit(settled, overdue);

            // Borrowing is a Loanee's business. The controller says so too, but an attribute is
            // one edit from being removed and this one guards money, so it is checked here as
            // well - a Loaner who reached this point should be told plainly, not silently
            // handed a limit they can never use.
            if (!await _userManager.IsInRoleAsync(user, Roles.Loanee))
            {
                result.Reasons.Add("Only a Loanee can request a loan.");
            }

            if (user.IsBlacklisted)
            {
                result.Reasons.Add("This account is blacklisted for missed repayments.");
            }

            if (!user.EmailConfirmed)
            {
                result.Reasons.Add("Verify your email address before requesting a loan.");
            }

            if (user.WalletCreated != true)
            {
                result.Reasons.Add("Your wallet is still being set up. Try again in a few minutes.");
            }

            // Checked here rather than only at disbursement so the borrower is told to set one
            // up front, instead of filling in the whole apply form and being refused at the end.
            // The client reads this flag to route them to the PIN screen.
            result.HasTransactionPin = await _pinService.HasPinAsync(user.Id);

            if (!result.HasTransactionPin)
            {
                result.Reasons.Add("Set your transaction PIN before requesting a loan.");
            }

            if (overdue > 0)
            {
                result.Reasons.Add($"You have {overdue} loan(s) past their payback date.");
            }
            else if (outstanding.Count > 0)
            {
                result.Reasons.Add("Settle your current loan before requesting another.");
            }

            if (openRequests > 0)
            {
                result.Reasons.Add("You already have a request waiting for a lender.");
            }

            result.CanApply = result.Reasons.Count == 0;

            if (!result.CanApply)
            {
                result.MaximumAmount = 0m;
            }

            return result;
        }

        private static int Score(int settled, int overdue) =>
            Math.Clamp(BaseScore + (settled * 40) - (overdue * 120), 300, 850);

        private static string Rating(int score) => score switch
        {
            >= 750 => "Excellent",
            >= 670 => "Good",
            >= 580 => "Fair",
            _ => "Poor",
        };

        private static decimal Limit(int settled, int overdue) =>
            overdue > 0 ? 0m : Math.Min(MaximumLimit, BaseLimit * (1 + settled));
    }
}
