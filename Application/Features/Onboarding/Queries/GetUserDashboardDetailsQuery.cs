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
                var userEmail = _userContext.Email;

                var user = await _userManager.FindByEmailAsync(userEmail);
                if (user == null)
                {
                    return new BaseResponse<UserDashboardDetailsDto>
                    {
                        success = false,
                        message = "User not found"
                    };
                }

                var userLoanRequests = await _unitOfWork.LoanRequestRepository
                    .GetAllQuery()
                    .Where(l => l.InitiatedBy == userEmail)
                    .ToArrayAsync(cancellationToken);

                var relatedTransactions = await _unitOfWork.WalletTransactionRepository
                    .GetAllQuery()
                    .Where(t => t.FromUserId == userEmail || t.ToUserId == userEmail)
                    .ToArrayAsync(cancellationToken);

                var totalRequested = userLoanRequests.Sum(l => l.Amount);
                var totalPaidBack = relatedTransactions
                    .Where(t => t.FromUserId == userEmail)
                    .Sum(t => t.TransactAmount);
                var outstandingAmount = totalRequested - totalPaidBack;

                var dueLoans = userLoanRequests
                    .Where(l => l.Status != LoanApprovalStatus.Initiated)
                    .ToArray();

                var dashboardDetails = new UserDashboardDetailsDto
                {
                    FirstName = user.FirstName ?? string.Empty,
                    LastName = user.LastName ?? string.Empty,
                    Email = user.Email ?? string.Empty,
                    PhoneNumber = user.PhoneNumber ?? string.Empty,
                    TotalBorrowedAmount = totalRequested,
                    TotalPaidAmount = totalPaidBack,
                    TotalOutstandingAmount = outstandingAmount,
                    Loans = userLoanRequests,
                    DueLoans = dueLoans,
                    Transactions = relatedTransactions,
                    WalletCreated = user.WalletCreated ?? false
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
                Log.Error("Error at GetUserDashboardDetailsQueryHandler", ex.Message);

                return new BaseResponse<UserDashboardDetailsDto>
                {
                    success = false,
                    message = "An error occurred while retrieving user dashboard details"
                };
            }
        }
    }
}