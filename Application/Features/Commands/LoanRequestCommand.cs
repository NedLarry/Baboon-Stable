using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Serilog;

namespace Application.Features.Commands
{
    public class LoanRequestCommand : IRequest<BaseResponse>
    {
        public decimal Amount { get; set; }

        public long DurationInMonths { get; set; }

        public decimal AmountToPayBack { get; set; }
    }

    public class LoanRequestCommandHandler : IRequestHandler<LoanRequestCommand, BaseResponse>
    {

        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;

        public LoanRequestCommandHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
        }

        public async Task<BaseResponse> Handle(LoanRequestCommand request,  CancellationToken cancellationToken)
        {
            try
            {
                var loanRequest = new LoanRequest
                { 
                    Amount = request.Amount,
                    DurationInMonths = request.DurationInMonths,
                    Status = LoanApprovalStatus.Initiated,
                    InitiatedBy = _userContext.Email,
                    CreatedAt = DateTime.UtcNow 
                };

                await _unitOfWork.LoanRequestRepository.InsertAsync(loanRequest);
                await _unitOfWork.CommitAsync();

                return new BaseResponse
                {
                    success = true,
                    message = "Loan request processed successfully"
                };
            }
            catch (Exception ex)
            {
                Log.Error("Error at LoanRequestCommandHandler", ex.Message);

                return new BaseResponse { success = false, message = "an error occured" };
            }

        }
    }
}
