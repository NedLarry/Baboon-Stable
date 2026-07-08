using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Serilog;

namespace Application.Features.Commands
{
    public class DisburseLoanCommand : IRequest<BaseResponse>
    {
        public long WalletId { get; set; }

        public decimal Amount { get; set; }

        public string LoanRequestInitiatedBy { get; set; }
    }

    public class DisburseLoanCommandHandler : IRequestHandler<DisburseLoanCommand, BaseResponse>
    {
        private readonly IUserContext _userContext;
        private readonly IUnitOfworkRepository _unitOfworkRepository;

        private readonly Object _lock = new Object();
        public DisburseLoanCommandHandler(IUserContext userContext, IUnitOfworkRepository unitOfworkRepository)
        {
            _userContext = userContext;
            _unitOfworkRepository = unitOfworkRepository;

        }
        public async Task<BaseResponse> Handle(DisburseLoanCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var walletToFund = await _unitOfworkRepository.WalletRepository.GetSingleAsync(c => c.Id.Equals(request.WalletId));

                if (walletToFund == null)
                {
                    Log.Information("Wallet to disburse to not found");

                    return new BaseResponse
                    {
                        success = true,
                        message = "Wallet not found"
                    };
                }

                //TODO: validations

                lock (_lock)
                {
                    walletToFund.Balance += request.Amount;
                    walletToFund.LastModifiedBy = _userContext.Email;
                    walletToFund.ModifiedAt = DateTime.UtcNow;
                }



                await _unitOfworkRepository.WalletRepository.UpdateAsync(walletToFund);

                await _unitOfworkRepository.WalletTransactionRepository.InsertAsync(new Domain.Persistence.Entities.WalletTransaction
                {
                    FromUserId = _userContext.Email,
                    ToUserId = request.LoanRequestInitiatedBy,
                    TransactAmount = request.Amount,
                    CreatedAt = DateTime.UtcNow
                });

                await _unitOfworkRepository.CommitAsync();

                return new BaseResponse { success = true, message = "Loan successfully approved" };
            }
            catch (Exception ex)
            {
                Log.Error("An error occured disbursing loan: {@err}", ex.Message);

                return new BaseResponse
                {
                    success = false,
                    message = "error occured disbursing loan"
                };
            }
        }
    }
}
