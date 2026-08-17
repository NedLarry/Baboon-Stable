using Application.Common.Behavior;
using Application.Features.Onboarding.Events;
using Domain.Dtos;
using Domain.Enums;
using Domain.Permissions;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using Application.Common.Helpers;

namespace Application.Features.Onboarding.Command
{
    public class RegisterUserCommand : IRequest<BaseResponse<RegisterUserCommandResponseDto>>, IAuditableRequest
    {
        public string AuditAction => "Account.Register";

        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }

        public string PhoneNumber { get; set; }

        /// <summary>
        /// Collected by the registration form. Both were accepted and silently dropped before,
        /// because neither the command nor ApplicationUser had anywhere to put them.
        /// </summary>
        public string? StateOfResidence { get; set; }

        public string? EmploymentStatus { get; set; }

        /// <summary>
        /// Loaner to lend, Loanee to borrow.
        /// </summary>
        public UserRole Role { get; set; }
    }

    public class RegisterUserCommandHandler : IRequestHandler<RegisterUserCommand, BaseResponse<RegisterUserCommandResponseDto>>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IPublisher _publisher;

        public RegisterUserCommandHandler(UserManager<ApplicationUser> userManager, IPublisher publisher)
        {
            _userManager = userManager;
            _publisher = publisher;
        }

        public async Task<BaseResponse<RegisterUserCommandResponseDto>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var user = new ApplicationUser
                {
                    UserName = request.Email,
                    Email = request.Email,
                    FirstName = request.FirstName,
                    LastName = request.LastName,
                    PhoneNumber = PhoneNumberValidatorHelper.stripNumber(request.PhoneNumber),
                    StateOfResidence = request.StateOfResidence,
                    EmploymentStatus = request.EmploymentStatus
                };

                var result = await _userManager.CreateAsync(user, request.Password);
                if (result.Succeeded)
                {
                    var roleName = MapRole(request.Role);
                    var roleResult = await _userManager.AddToRoleAsync(user, roleName);

                    if (!roleResult.Succeeded)
                    {
                        // A user without their role cannot be authorised for anything, so the
                        // registration is rolled back rather than left half-applied.
                        var roleErrors = string.Join(", ", roleResult.Errors.Select(e => e.Description));
                        Log.Error("Could not assign role {Role} to {Email}: {Errors}. Rolling back registration.",
                            roleName, request.Email, roleErrors);

                        await _userManager.DeleteAsync(user);

                        return new BaseResponse<RegisterUserCommandResponseDto>
                        {
                            success = false,
                            message = "User registration failed: could not assign the requested role."
                        };
                    }

                    Log.Information("User {Email} registered successfully as {Role}", request.Email, roleName);

                    await PublishUserRegisteredAsync(user, cancellationToken);

                    return new BaseResponse<RegisterUserCommandResponseDto>
                    {
                        success = true,
                        message = "User registered successfully. Kindly login with your email.",
                        data = new RegisterUserCommandResponseDto
                        {
                            Email = user.Email,
                            Role = roleName
                        }
                    };
                }
                else
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                    Log.Warning("User registration failed for {Email}: {Errors}", request.Email, errors);
                    return new BaseResponse<RegisterUserCommandResponseDto>
                    {
                        success = false,
                        message = $"User registration failed: {errors}",
                    };
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error occurred while registering user");
                return new BaseResponse<RegisterUserCommandResponseDto>
                {
                    success = false,
                    message = "An error occured creating the user",
                };
            }
        }

        /// <summary>
        /// The account already exists by this point, so a consumer blowing up must not turn a
        /// successful registration into a failed one - the event is logged and swallowed instead.
        /// </summary>
        private async Task PublishUserRegisteredAsync(ApplicationUser user, CancellationToken cancellationToken)
        {
            try
            {
                await _publisher.Publish(new UserRegisteredEvent(user.Id, user.Email), cancellationToken);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Could not publish {Event} for {Email}. The account stands; its follow-up work will be retried by the background job.",
                    nameof(UserRegisteredEvent), user.Email);
            }
        }

        private static string MapRole(UserRole role) => role switch
        {
            UserRole.Loaner => Roles.Loaner,
            UserRole.Loanee => Roles.Loanee,
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unsupported registration role")
        };
    }
}
