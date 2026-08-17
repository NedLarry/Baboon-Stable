using Application.Common.Mapping;
using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Permissions;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Onboarding.Queries;

public class GetUserDashboardDetailsQuery : IRequest<BaseResponse<UserDashboardDetailsDto>>
{
    public class GetUserDashboardDetailsQueryHandler : IRequestHandler<GetUserDashboardDetailsQuery, BaseResponse<UserDashboardDetailsDto>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILoanEligibilityService _eligibilityService;
        private readonly ITransactionPinService _pinService;

        public GetUserDashboardDetailsQueryHandler(
            IUnitOfworkRepository unitOfWork,
            IUserContext userContext,
            UserManager<ApplicationUser> userManager,
            ILoanEligibilityService eligibilityService,
            ITransactionPinService pinService)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
            _userManager = userManager;
            _eligibilityService = eligibilityService;
            _pinService = pinService;
        }

        public async Task<BaseResponse<UserDashboardDetailsDto>> Handle(GetUserDashboardDetailsQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var userId = _userContext.UserId;

                var user = await _userManager.FindByIdAsync(userId ?? string.Empty);
                if (user == null)
                {
                    return new BaseResponse<UserDashboardDetailsDto>
                    {
                        success = false,
                        message = "User not found"
                    };
                }

                var roles = await _userManager.GetRolesAsync(user);
                var isLender = roles.Contains(Roles.Loaner);

                // Also matched on user id. The ledger's foreign keys have always been ids while
                // this query looked them up by email, so the statement came back empty.
                var transactions = await _unitOfWork.WalletTransactionRepository
                    .GetAllQuery()
                    .Include(t => t.FromUser)
                    .Include(t => t.ToUser)
                    .Where(t => t.FromUserId == userId || t.ToUserId == userId)
                    .OrderByDescending(t => t.CreatedAt)
                    .Take(50)
                    .ToListAsync(cancellationToken);

                var wallet = await _unitOfWork.WalletRepository
                    .GetAllQuery()
                    .Include(w => w.WalletAccount)
                    .FirstOrDefaultAsync(w => w.UserId == userId, cancellationToken);

                var dashboard = new UserDashboardDetailsDto
                {
                    FirstName = user.FirstName ?? string.Empty,
                    LastName = user.LastName ?? string.Empty,
                    Email = user.Email ?? string.Empty,
                    PhoneNumber = user.PhoneNumber ?? string.Empty,
                    Roles = roles,
                    DashboardType = isLender ? "Lender" : "Borrower",

                    Transactions = transactions.Select(t => t.ToDto(userId!)).ToArray(),
                    WalletCreated = user.WalletCreated ?? false,
                    WalletBalance = wallet?.Balance ?? 0m,
                    Wallet = wallet?.ToDto(),
                    HasTransactionPin = await _pinService.HasPinAsync(user.Id),
                };

                // Only the half that matches the role is built. A lender has no borrowings and a
                // borrower has no funded book, so returning both filled every other screen with
                // zeroes and made the two dashboards indistinguishable.
                if (isLender)
                {
                    dashboard.Lending = await BuildLenderViewAsync(userId!, cancellationToken);
                }
                else
                {
                    dashboard.Borrowing = await BuildBorrowerViewAsync(user, cancellationToken);
                }

                return new BaseResponse<UserDashboardDetailsDto>
                {
                    success = true,
                    message = "User dashboard details retrieved successfully",
                    data = dashboard
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetUserDashboardDetailsQueryHandler: {@error}", ex.Message);

                return new BaseResponse<UserDashboardDetailsDto>
                {
                    success = false,
                    message = "An error occurred while retrieving user dashboard details"
                };
            }
        }

        private async Task<BorrowerDashboardDto> BuildBorrowerViewAsync(ApplicationUser user, CancellationToken cancellationToken)
        {
            var borrowerName = LoanMappings.FullName(user);

            // Matched on UserId. This used to filter on InitiatedBy, an email, which meant a
            // loan stopped belonging to its borrower the moment their email changed.
            var loans = await _unitOfWork.LoanRequestRepository
                .GetForBorrower(user.Id)
                .ToListAsync(cancellationToken);

            var outstanding = loans.Where(l => l.Status.IsOutstanding()).ToList();
            var nextDue = outstanding.OrderBy(l => l.PaybackDate).FirstOrDefault();

            var eligibility = await _eligibilityService.EvaluateAsync(user, cancellationToken);

            return new BorrowerDashboardDto
            {
                // Borrowed means money actually received, so requests still waiting for a lender
                // are excluded - the old total summed every request ever opened.
                TotalBorrowedAmount = loans.Where(l => l.Status.IsFunded()).Sum(l => l.Amount),
                TotalPaidAmount = loans.Sum(l => l.AmountRepaid),
                TotalOutstandingAmount = outstanding.Sum(l => l.OutstandingAmount),

                Loans = loans.Select(l => l.ToDetailsDto(borrowerName)).ToArray(),
                DueLoans = loans.Where(l => l.IsDue()).Select(l => l.ToDetailsDto(borrowerName)).ToArray(),
                NextRepaymentDate = nextDue?.PaybackDate,
                NextRepaymentAmount = nextDue?.OutstandingAmount ?? 0m,

                CanRequestLoan = eligibility.CanApply,
                MaximumLoanAmount = eligibility.MaximumAmount,
                CreditRating = eligibility.CreditRating,
            };
        }

        private async Task<LenderDashboardDto> BuildLenderViewAsync(string lenderUserId, CancellationToken cancellationToken)
        {
            var funded = await _unitOfWork.LoanRequestRepository
                .GetForLender(lenderUserId)
                .Include(l => l.User)
                .ToListAsync(cancellationToken);

            var openOnMarket = await _unitOfWork.LoanRequestRepository
                .GetAllQuery()
                .CountAsync(l => l.Status == LoanApprovalStatus.Initiated && l.UserId != lenderUserId, cancellationToken);

            return new LenderDashboardDto
            {
                FundedLoans = funded.Select(l => l.ToFundedDto(LoanMappings.FullName(l.User))).ToArray(),
                TotalDisbursed = funded.Sum(l => l.Amount),
                OutstandingToCollect = funded.Where(l => l.Status.IsOutstanding()).Sum(l => l.OutstandingAmount),
                TotalCollected = funded.Sum(l => l.AmountRepaid),
                ActiveLoanCount = funded.Count(l => l.Status.IsOutstanding()),
                OpenRequestsOnMarket = openOnMarket,
            };
        }
    }
}
