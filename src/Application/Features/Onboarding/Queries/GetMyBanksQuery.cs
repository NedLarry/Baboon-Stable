using Application.Common.Mapping;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Onboarding.Queries;

/// <summary>
/// The caller's saved bank accounts. Distinct from <c>get-banks</c>, which returns the
/// provider's directory of every institution in the country.
/// </summary>
public class GetMyBanksQuery : IRequest<BaseResponse<BankDto[]>>
{
}

public class GetMyBanksQueryHandler : IRequestHandler<GetMyBanksQuery, BaseResponse<BankDto[]>>
{
    private readonly IUnitOfworkRepository _unitOfWork;
    private readonly IUserContext _userContext;

    public GetMyBanksQueryHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext)
    {
        _unitOfWork = unitOfWork;
        _userContext = userContext;
    }

    public async Task<BaseResponse<BankDto[]>> Handle(GetMyBanksQuery request, CancellationToken cancellationToken)
    {
        try
        {
            var banks = await _unitOfWork.BankRepository
                .GetAllQuery()
                .Where(b => b.UserId == _userContext.UserId)
                .OrderByDescending(b => b.CreatedAt)
                .ToListAsync(cancellationToken);

            return new BaseResponse<BankDto[]>
            {
                success = true,
                message = "Bank accounts retrieved successfully",
                data = banks.Select(b => b.ToDto()).ToArray()
            };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error at GetMyBanksQueryHandler: {@error}", ex.Message);

            return new BaseResponse<BankDto[]>
            {
                success = false,
                message = "An error occurred while retrieving your bank accounts"
            };
        }
    }
}
