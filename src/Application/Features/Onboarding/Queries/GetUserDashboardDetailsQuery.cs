using Application.Common.Mapping;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

public class GetUserDashboardDetailsQuery : IRequest<BaseResponse<UserDashboardDetailsDto>>
{
    public class GetUserDashboardDetailsQueryHandler : IRequestHandler<GetUserDashboardDetailsQuery, BaseResponse<UserDashboardDetailsDto>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;
        private readonly UserManager<ApplicationUser> _userManager;

        public GetUserDashboardDetailsQueryHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext, UserManager<ApplicationUser> userManager)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
            _userManager = userManager;
        }

        public async Task<BaseResponse<UserDashboardDetailsDto>> Handle(GetUserDashboardDetailsQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var userId = _userContext.UserId;

                var user = await _userManager.FindByIdAsync(userId);
                if (user == null)
                {
                    return new BaseResponse<UserDashboardDetailsDto>
                    {
                        success = false,
                        message = "User not found"
                    };
                }

                var borrowerName = LoanMappings.FullName(user);

                // Matched on UserId. This used to filter on InitiatedBy, an email, which meant a
                // loan stopped belonging to its borrower the moment their email changed.
                var myLoans = await _unitOfWork.LoanRequestRepository
                    .GetForBorrower(userId)
                    .ToListAsync(cancellationToken);

                var fundedLoans = await _unitOfWork.LoanRequestRepository
                    .GetForLender(userId)
                    .Include(l => l.User)
                    .ToListAsync(cancellationToken);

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

                var outstandingLoans = myLoans.Where(l => l.Status.IsOutstanding()).ToList();
                var nextDue = outstandingLoans.OrderBy(l => l.PaybackDate).FirstOrDefault();

                var dashboardDetails = new UserDashboardDetailsDto
                {
                    FirstName = user.FirstName ?? string.Empty,
                    LastName = user.LastName ?? string.Empty,
                    Email = user.Email ?? string.Empty,
                    PhoneNumber = user.PhoneNumber ?? string.Empty,
                    Roles = await _userManager.GetRolesAsync(user),

                    // Borrowed means money actually received, so requests still waiting for a
                    // lender are excluded - the old total summed every request ever opened.
                    TotalBorrowedAmount = myLoans.Where(l => l.Status.IsFunded()).Sum(l => l.Amount),
                    TotalPaidAmount = myLoans.Sum(l => l.AmountRepaid),
                    TotalOutstandingAmount = outstandingLoans.Sum(l => l.OutstandingAmount),

                    Loans = myLoans.Select(l => l.ToDetailsDto(borrowerName)).ToArray(),
                    DueLoans = myLoans.Where(l => l.IsDue()).Select(l => l.ToDetailsDto(borrowerName)).ToArray(),
                    NextRepaymentDate = nextDue?.PaybackDate,
                    NextRepaymentAmount = nextDue?.OutstandingAmount ?? 0m,

                    FundedLoans = fundedLoans.Select(l => l.ToFundedDto(LoanMappings.FullName(l.User))).ToArray(),
                    TotalDisbursed = fundedLoans.Sum(l => l.Amount),
                    OutstandingToCollect = fundedLoans.Where(l => l.Status.IsOutstanding()).Sum(l => l.OutstandingAmount),

                    Transactions = transactions.Select(t => t.ToDto(userId)).ToArray(),
                    WalletCreated = user.WalletCreated ?? false,
                    WalletBalance = wallet?.Balance ?? 0m,
                    Wallet = wallet?.ToDto(),
                };

                return new BaseResponse<UserDashboardDetailsDto>
                {
                    success = true,
                    message = "User dashboard details retrieved successfully",
                    data = dashboardDetails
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
    }
}
