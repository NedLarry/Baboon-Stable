using Application.Common.Mapping;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Loans.Queries
{
    public class GetLoanByIdQuery : IRequest<BaseResponse<LoanDetailsDto>>
    {
        public long LoanId { get; set; }
    }

    public class GetLoanByIdQueryHandler : IRequestHandler<GetLoanByIdQuery, BaseResponse<LoanDetailsDto>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;

        public GetLoanByIdQueryHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
        }

        public async Task<BaseResponse<LoanDetailsDto>> Handle(GetLoanByIdQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var callerId = _userContext.UserId;

                var loan = await _unitOfWork.LoanRequestRepository
                    .GetAllQuery()
                    .Include(l => l.User)
                    .FirstOrDefaultAsync(l => l.Id == request.LoanId, cancellationToken);

                if (loan is null)
                {
                    return new BaseResponse<LoanDetailsDto> { success = false, message = "Loan not found" };
                }

                // A loan is only visible to the two parties to it. Anyone else gets the same
                // answer as a loan that does not exist, so this cannot be used to probe for ids.
                var isBorrower = loan.UserId == callerId;
                var isLender = loan.ApprovedByUserId == callerId;

                if (!isBorrower && !isLender)
                {
                    Log.Information("User {UserId} asked for loan {LoanId} they are not party to", callerId, request.LoanId);
                    return new BaseResponse<LoanDetailsDto> { success = false, message = "Loan not found" };
                }

                var details = loan.ToDetailsDto(LoanMappings.FullName(loan.User));

                var repayments = await _unitOfWork.WalletTransactionRepository
                    .GetAllQuery()
                    .Include(t => t.FromUser)
                    .Include(t => t.ToUser)
                    .Where(t => t.LoanRequestId == loan.Id && t.Type == WalletTransactionType.Repayment)
                    .OrderByDescending(t => t.CreatedAt)
                    .ToListAsync(cancellationToken);

                details.Repayments = repayments.Select(t => t.ToDto(callerId)).ToArray();

                return new BaseResponse<LoanDetailsDto>
                {
                    success = true,
                    message = "Loan retrieved successfully",
                    data = details
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetLoanByIdQueryHandler: {@error}", ex.Message);

                return new BaseResponse<LoanDetailsDto>
                {
                    success = false,
                    message = "An error occurred while retrieving the loan"
                };
            }
        }
    }
}
