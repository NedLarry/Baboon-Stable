using Application.Common.Helpers;
using Domain.Dtos;
using MediatR;

namespace Application.Features.Onboarding.Queries;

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

        // A null result means the lookup failed upstream; reporting success here hides that
        // from the caller, who cannot tell an outage apart from an empty bank list.
        if (banksLookup is null)
        {
            return new BaseResponse<NombaBanksLookup>
            {
                success = false,
                message = "Banks could not be retrieved at this time. Please try again later."
            };
        }

        return new BaseResponse<NombaBanksLookup>
        {
            success = true,
            message = "Banks retrieved successfully.",
            data = banksLookup
        };
    }
}