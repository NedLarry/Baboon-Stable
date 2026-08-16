using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Commands
{
    /// <summary>
    /// The second half of the legacy approve-then-disburse pair, kept for callers already on it.
    /// </summary>
    /// <remarks>
    /// Rewritten to key on the loan rather than a raw <c>WalletId</c>. It previously credited
    /// the borrower's wallet without debiting anyone, never loaded the loan (so the status
    /// stayed <c>Approved</c> forever), and answered <c>success = true</c> when the wallet was
    /// missing. New callers should use <see cref="FundLoanCommand"/>, which does the approval
    /// in the same call.
    /// </remarks>
    public class DisburseLoanCommand : IRequest<BaseResponse<FundedLoanDto>>
    {
        public long LoanRequestId { get; set; }
    }

    public class DisburseLoanCommandHandler : IRequestHandler<DisburseLoanCommand, BaseResponse<FundedLoanDto>>
    {
        private readonly IUserContext _userContext;
        private readonly ILoanFundingService _fundingService;

        public DisburseLoanCommandHandler(IUserContext userContext, ILoanFundingService fundingService)
        {
            _userContext = userContext;
            _fundingService = fundingService;
        }

        public async Task<BaseResponse<FundedLoanDto>> Handle(DisburseLoanCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var (success, message, loan) = await _fundingService.FundAsync(
                    request.LoanRequestId, _userContext.UserId, requireApproved: true, cancellationToken);

                return new BaseResponse<FundedLoanDto> { success = success, message = message, data = loan };
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Log.Warning(ex, "Concurrent wallet update while disbursing loan {LoanId}", request.LoanRequestId);

                return new BaseResponse<FundedLoanDto>
                {
                    success = false,
                    message = "That wallet was being used by another payment. Please try again."
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "An error occured disbursing loan {LoanId}: {@err}", request.LoanRequestId, ex.Message);

                return new BaseResponse<FundedLoanDto> { success = false, message = "error occured disbursing loan" };
            }
        }
    }
}
