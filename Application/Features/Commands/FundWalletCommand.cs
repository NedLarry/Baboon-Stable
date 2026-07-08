using Domain.Dtos;
using Domain.Repositories.interfaces;
using MediatR;

public class FundWalletCommand : IRequest<BaseResponse>
{
    public string BankAccountNumber { get; set; }
    public decimal Amount { get; set; }
}

public class FundWalletCommandHandler : IRequestHandler<FundWalletCommand, BaseResponse>
{
    private readonly IUnitOfworkRepository _unitOfWorkRepository;
    private Object _lock = new Object();

    public FundWalletCommandHandler(IUnitOfworkRepository unitOfWorkRepository)
    {
        _unitOfWorkRepository = unitOfWorkRepository;
    }

    public async Task<BaseResponse> Handle(FundWalletCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _unitOfWorkRepository.WalletRepository.GetSingleAsync(w => w.WalletIdentifier == request.BankAccountNumber);

        if (wallet == null)
        {
            return new BaseResponse
            {
                success = false,
                message = "Wallet not found"
            };
        }

        lock (_lock)
        {
            wallet.Balance += request.Amount;
        }

        await _unitOfWorkRepository.WalletRepository.UpdateAsync(wallet);
        await _unitOfWorkRepository.CommitAsync();
        


        return new BaseResponse
        {
            success = true,
            message = "Wallet funded successfully"
        };
    }
}