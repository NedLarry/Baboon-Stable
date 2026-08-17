using Application.Common.Behavior;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace Application.Features.UserProfile.Commands
{
    /// <summary>
    /// Ends the session by revoking the stored refresh token.
    /// </summary>
    /// <remarks>
    /// The client's logout was an empty method, and nothing ever cleared
    /// <see cref="ApplicationUser.RefreshToken"/> - so a token handed out at login stayed
    /// valid for its full four days after the user thought they had signed out.
    /// The access token itself is stateless and still runs to its own expiry; revoking the
    /// refresh token is what stops the session being renewed.
    /// </remarks>
    public class LogoutCommand : IRequest<BaseResponse>, IAuditableRequest
    {
        public string AuditAction => "Account.Logout";
    }

    public class LogoutCommandHandler : IRequestHandler<LogoutCommand, BaseResponse>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUserContext _userContext;

        public LogoutCommandHandler(UserManager<ApplicationUser> userManager, IUserContext userContext)
        {
            _userManager = userManager;
            _userContext = userContext;
        }

        public async Task<BaseResponse> Handle(LogoutCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(_userContext.UserId);
                if (user is null)
                {
                    // Already gone as far as the caller is concerned - report success so a
                    // client can always clear its own state.
                    return new BaseResponse { success = true, message = "Signed out." };
                }

                user.RefreshToken = null;
                user.RefreshTokenExpiryTime = null;

                var result = await _userManager.UpdateAsync(user);

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                    Log.Error("Could not revoke the refresh token for {Email}: {Errors}", user.Email, errors);

                    return new BaseResponse { success = false, message = "Could not sign you out. Please try again." };
                }

                Log.Information("User {Email} signed out", user.Email);

                return new BaseResponse { success = true, message = "Signed out." };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at LogoutCommandHandler: {@error}", ex.Message);

                return new BaseResponse { success = false, message = "An error occurred while signing you out" };
            }
        }
    }
}
