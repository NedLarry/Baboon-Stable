using Application.Features.UserProfile.Commands;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace Application.Features.UserProfile.Queries
{
    /// <summary>
    /// The caller's own profile, as the profile screen loads it. The existing
    /// <c>GetAccountDetailsById</c> and <c>GetAccountDetailsByEmail</c> take the identity from
    /// the query string, which is not the same thing.
    /// </summary>
    public class GetMyProfileQuery : IRequest<BaseResponse<UserProfileDto>>
    {
    }

    public class GetMyProfileQueryHandler : IRequestHandler<GetMyProfileQuery, BaseResponse<UserProfileDto>>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUserContext _userContext;

        public GetMyProfileQueryHandler(UserManager<ApplicationUser> userManager, IUserContext userContext)
        {
            _userManager = userManager;
            _userContext = userContext;
        }

        public async Task<BaseResponse<UserProfileDto>> Handle(GetMyProfileQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(_userContext.UserId);
                if (user is null)
                {
                    return new BaseResponse<UserProfileDto> { success = false, message = "User not found" };
                }

                return new BaseResponse<UserProfileDto>
                {
                    success = true,
                    message = "Profile retrieved successfully",
                    data = await ProfileMapper.ToDtoAsync(user, _userManager)
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetMyProfileQueryHandler: {@error}", ex.Message);

                return new BaseResponse<UserProfileDto> { success = false, message = "An error occurred while retrieving your profile" };
            }
        }
    }
}
