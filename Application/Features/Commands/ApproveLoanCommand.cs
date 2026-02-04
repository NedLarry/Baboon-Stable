using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Serilog;

namespace Application.Features.Commands
{
    public class ApproveLoanCommand : IRequest<BaseResponse>
    {
        public long LoanRequestId { get; set; }
    }

    public class ApproveLoanCommandHandler : IRequestHandler<ApproveLoanCommand, BaseResponse>
    {
        private readonly IUserContext _userContext;
        private readonly IUnitOfworkRepository _unitOfworkRepository;

        public ApproveLoanCommandHandler(IUserContext userContext, IUnitOfworkRepository unitOfworkRepository)
        {
            _userContext = userContext;
            _unitOfworkRepository = unitOfworkRepository;
        }


        public async Task<BaseResponse> Handle(ApproveLoanCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var approverEmail = _userContext.Email;

                var theLoanToApprove = await _unitOfworkRepository.LoanRequestRepository.GetSingleAsync(l => l.Id.Equals(request.LoanRequestId));
                if (theLoanToApprove == null)
                {
                    Log.Information("Loan with Id does not exists : {@loanId}", request.LoanRequestId);
                    return new BaseResponse
                    {
                        success = false,
                        message = "Loan request not found"
                    };
                }

                theLoanToApprove.ApprovedBy = approverEmail;
                theLoanToApprove.Status = LoanApprovalStatus.Approved;
                theLoanToApprove.LastModifiedBy = approverEmail;
                theLoanToApprove.ModifiedAt = DateTime.UtcNow;

                await _unitOfworkRepository.LoanRequestRepository.UpdateAsync(theLoanToApprove);
                await _unitOfworkRepository.CommitAsync();

                return new BaseResponse { success = true, message = "Loan successfully approved" };

            }
            catch (Exception ex)
            {
                Log.Error("An error occured approving loan: {@err}", ex.Message);

                return new BaseResponse
                {
                    success = false,
                    message = "error occured approving loan"
                };
            }
        }
    }
}
