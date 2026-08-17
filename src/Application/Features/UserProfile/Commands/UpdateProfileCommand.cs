using Application.Common.Behavior;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using Application.Common.Helpers;

namespace Application.Features.UserProfile.Commands
{
    /// <summary>
    /// Replaces the caller's own profile. The identity comes from the token, never from a
    /// route id - the client aimed at <c>/api/users/{id}</c>, which would have let anyone
    /// edit anyone.
    /// </summary>
    public class UpdateProfileCommand : IRequest<BaseResponse<UserProfileDto>>, IAuditableRequest
    {
        public string AuditAction => "Account.UpdateProfile";

        public string FirstName { get; set; }

        public string LastName { get; set; }

        public string? PhoneNumber { get; set; }

        public string? StateOfResidence { get; set; }

        public string? EmploymentStatus { get; set; }

        public string? BVN { get; set; }

        public string? NIN { get; set; }
    }

    public class UpdateProfileCommandHandler : IRequestHandler<UpdateProfileCommand, BaseResponse<UserProfileDto>>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUserContext _userContext;

        public UpdateProfileCommandHandler(UserManager<ApplicationUser> userManager, IUserContext userContext)
        {
            _userManager = userManager;
            _userContext = userContext;
        }

        public async Task<BaseResponse<UserProfileDto>> Handle(UpdateProfileCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(_userContext.UserId);
                if (user is null)
                {
                    return new BaseResponse<UserProfileDto> { success = false, message = "User not found" };
                }

                // Email is not editable here. It is the login identifier and it is what the
                // verification token was issued against, so changing it needs its own
                // re-verification flow rather than riding along on a profile save.
                user.FirstName = request.FirstName;
                user.LastName = request.LastName;
                user.StateOfResidence = request.StateOfResidence;
                user.EmploymentStatus = request.EmploymentStatus;
                user.BVN = request.BVN;
                user.NIN = request.NIN;

                if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
                {
                    user.PhoneNumber = PhoneNumberValidatorHelper.stripNumber(request.PhoneNumber);
                }

                var result = await _userManager.UpdateAsync(user);

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                    Log.Warning("Profile update failed for {Email}: {Errors}", user.Email, errors);

                    return new BaseResponse<UserProfileDto> { success = false, message = $"Profile update failed: {errors}" };
                }

                Log.Information("Profile updated for {Email}", user.Email);

                return new BaseResponse<UserProfileDto>
                {
                    success = true,
                    message = "Profile updated successfully",
                    data = await ProfileMapper.ToDtoAsync(user, _userManager)
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at UpdateProfileCommandHandler: {@error}", ex.Message);

                return new BaseResponse<UserProfileDto> { success = false, message = "An error occurred while updating your profile" };
            }
        }
    }

    internal static class ProfileMapper
    {
        public static async Task<UserProfileDto> ToDtoAsync(ApplicationUser user, UserManager<ApplicationUser> userManager) => new()
        {
            UserId = user.Id,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber,
            StateOfResidence = user.StateOfResidence,
            EmploymentStatus = user.EmploymentStatus,
            BVN = user.BVN,
            NIN = user.NIN,
            EmailConfirmed = user.EmailConfirmed,
            WalletCreated = user.WalletCreated ?? false,
            Roles = await userManager.GetRolesAsync(user),
        };
    }
}
