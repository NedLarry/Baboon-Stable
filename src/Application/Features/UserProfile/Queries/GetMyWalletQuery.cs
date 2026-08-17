using Application.Common.Mapping;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.UserProfile.Queries
{
    /// <summary>
    /// The signed-in user's own wallet. The overview screen hardcoded a mock balance because a
    /// wallet was only readable through the Admin endpoints.
    /// </summary>
    public class GetMyWalletQuery : IRequest<BaseResponse<WalletDto>>
    {
    }

    public class GetMyWalletQueryHandler : IRequestHandler<GetMyWalletQuery, BaseResponse<WalletDto>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;

        public GetMyWalletQueryHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
        }

        public async Task<BaseResponse<WalletDto>> Handle(GetMyWalletQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var wallet = await _unitOfWork.WalletRepository
                    .GetAllQuery()
                    .Include(w => w.WalletAccount)
                    .FirstOrDefaultAsync(w => w.UserId == _userContext.UserId, cancellationToken);

                if (wallet is null)
                {
                    // Not an error: sign-up kicks wallet creation off in the background, so a
                    // brand new user can legitimately get here before it lands.
                    return new BaseResponse<WalletDto>
                    {
                        success = false,
                        message = "Your wallet is still being set up. Try again in a few minutes."
                    };
                }

                return new BaseResponse<WalletDto>
                {
                    success = true,
                    message = "Wallet retrieved successfully",
                    data = wallet.ToDto()
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetMyWalletQueryHandler: {@error}", ex.Message);

                return new BaseResponse<WalletDto>
                {
                    success = false,
                    message = "An error occurred while retrieving your wallet"
                };
            }
        }
    }
}
