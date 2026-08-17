using Application.Common.Behavior;
using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Loans.Commands
{
    /// <summary>
    /// Approve and disburse in one call, keyed on the loan.
    /// </summary>
    /// <remarks>
    /// The client's marketplace has a single "approve and fund" button, but the API asked for
    /// two calls and the second one wanted a <c>WalletId</c> the client had no way to know.
    /// The borrower's wallet is resolved from the loan instead.
    /// </remarks>
    public class FundLoanCommand : IRequest<BaseResponse<FundedLoanDto>>, IPinProtectedRequest, IAuditableRequest
    {
        public long LoanId { get; set; }

        /// <summary>Confirms the lender authorised putting their money out.</summary>
        public string? TransactionPin { get; set; }

        public string AuditAction => "Loan.Fund";

        public string? AuditEntityType => nameof(Domain.Persistence.Entities.LoanRequest);

        public string? AuditEntityId => LoanId.ToString();
    }

    public class FundLoanCommandHandler : IRequestHandler<FundLoanCommand, BaseResponse<FundedLoanDto>>
    {
        private readonly IUserContext _userContext;
        private readonly ILoanFundingService _fundingService;

        public FundLoanCommandHandler(IUserContext userContext, ILoanFundingService fundingService)
        {
            _userContext = userContext;
            _fundingService = fundingService;
        }

        public async Task<BaseResponse<FundedLoanDto>> Handle(FundLoanCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var (success, message, loan) = await _fundingService.FundAsync(
                    request.LoanId, _userContext.UserId, requireApproved: false, cancellationToken);

                return new BaseResponse<FundedLoanDto> { success = success, message = message, data = loan };
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Log.Warning(ex, "Concurrent wallet update while funding loan {LoanId}", request.LoanId);

                return new BaseResponse<FundedLoanDto>
                {
                    success = false,
                    message = "That wallet was being used by another payment. Please try again."
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "An error occured funding loan {LoanId}: {@err}", request.LoanId, ex.Message);

                return new BaseResponse<FundedLoanDto> { success = false, message = "error occured funding loan" };
            }
        }
    }
}
