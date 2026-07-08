using Domain.Dtos;
using MediatR;

public class TransferToBankCommand : IRequest<BaseResponse<NombaTransferResponse>>
{
    public string accountNumber { get; set; }
    public string bankCode { get; set; }
    public decimal amount { get; set; }
    public string narration { get; set; }
}

public class TransferToBankCommandHandler : IRequestHandler<TransferToBankCommand, BaseResponse<NombaTransferResponse>>
{
    private readonly INombaApiService _nombaApiService;

    public TransferToBankCommandHandler(INombaApiService nombaApiService)
    {
        _nombaApiService = nombaApiService;
    }

    public async Task<BaseResponse<NombaTransferResponse>> Handle(TransferToBankCommand request, CancellationToken cancellationToken)
    {
        var transferResponse = await _nombaApiService.TransferFromSubAccount(request.accountNumber, request.bankCode, request.amount, request.narration);
        return new BaseResponse<NombaTransferResponse>
        {
            success = true,
            message = "Transfer to bank initiated successfully.",
            data = transferResponse
        };
    }
}