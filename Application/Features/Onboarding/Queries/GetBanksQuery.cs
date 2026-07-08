using Domain.Dtos;
using MediatR;

public class GetBanksQuery : IRequest<BaseResponse<NombaBanksLookup>>
{
}

public class GetBanksQueryHandler : IRequestHandler<GetBanksQuery, BaseResponse<NombaBanksLookup>>
{
    private readonly INombaApiService _nombaApiService;

    public GetBanksQueryHandler(INombaApiService nombaApiService)
    {
        _nombaApiService = nombaApiService;
    }

    public async Task<BaseResponse<NombaBanksLookup>> Handle(GetBanksQuery request, CancellationToken cancellationToken)
    {
        var banksLookup = await _nombaApiService.GetNombaBanksAsync();
        return new BaseResponse<NombaBanksLookup>
        {
            success = true,
            message = "Banks retrieved successfully.",
            data = banksLookup
        };
    }
}