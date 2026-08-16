using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using Zedvance.Services.Identity.Application.Helpers;

namespace Application.Features.Accounts.Commands
{
    /// <summary>
    /// Updates single profile fields, backing the inline edits on the profile screen.
    /// </summary>
    /// <remarks>
    /// The client sends <c>{ fieldName: fieldValue }</c>, so this takes a dictionary. Every key
    /// is checked against an explicit allow-list: reflecting a caller-supplied name onto the
    /// entity would let anyone set <c>EmailConfirmed</c> or <c>IsBlacklisted</c> on themselves.
    /// </remarks>
    public class PatchProfileCommand : IRequest<BaseResponse<UserProfileDto>>
    {
        public Dictionary<string, string?> Fields { get; set; } = new();
    }

    public class PatchProfileCommandHandler : IRequestHandler<PatchProfileCommand, BaseResponse<UserProfileDto>>
    {
        /// <summary>The only fields a user may change about themselves.</summary>
        private static readonly Dictionary<string, Action<ApplicationUser, string?>> Editable =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["firstName"] = (u, v) => u.FirstName = v ?? u.FirstName,
                ["lastName"] = (u, v) => u.LastName = v ?? u.LastName,
                ["phoneNumber"] = (u, v) =>
                {
                    if (!string.IsNullOrWhiteSpace(v)) u.PhoneNumber = PhoneNumberValidatorHelper.stripNumber(v);
                },
                ["stateOfResidence"] = (u, v) => u.StateOfResidence = v,
                ["employmentStatus"] = (u, v) => u.EmploymentStatus = v,
                ["bvn"] = (u, v) => u.BVN = v,
                ["nin"] = (u, v) => u.NIN = v,
            };

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUserContext _userContext;

        public PatchProfileCommandHandler(UserManager<ApplicationUser> userManager, IUserContext userContext)
        {
            _userManager = userManager;
            _userContext = userContext;
        }

        public async Task<BaseResponse<UserProfileDto>> Handle(PatchProfileCommand request, CancellationToken cancellationToken)
        {
            try
            {
                if (request.Fields is null || request.Fields.Count == 0)
                {
                    return new BaseResponse<UserProfileDto> { success = false, message = "No fields to update." };
                }

                var rejected = request.Fields.Keys.Where(key => !Editable.ContainsKey(key)).ToList();
                if (rejected.Count > 0)
                {
                    return new BaseResponse<UserProfileDto>
                    {
                        success = false,
                        message = $"These fields cannot be changed here: {string.Join(", ", rejected)}."
                    };
                }

                var user = await _userManager.FindByIdAsync(_userContext.UserId);
                if (user is null)
                {
                    return new BaseResponse<UserProfileDto> { success = false, message = "User not found" };
                }

                foreach (var (field, value) in request.Fields)
                {
                    Editable[field](user, value);
                }

                var result = await _userManager.UpdateAsync(user);

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                    Log.Warning("Profile patch failed for {Email}: {Errors}", user.Email, errors);

                    return new BaseResponse<UserProfileDto> { success = false, message = $"Update failed: {errors}" };
                }

                Log.Information("Patched {Fields} for {Email}", string.Join(", ", request.Fields.Keys), user.Email);

                return new BaseResponse<UserProfileDto>
                {
                    success = true,
                    message = "Profile updated successfully",
                    data = await ProfileMapper.ToDtoAsync(user, _userManager)
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at PatchProfileCommandHandler: {@error}", ex.Message);

                return new BaseResponse<UserProfileDto> { success = false, message = "An error occurred while updating your profile" };
            }
        }
    }
}
