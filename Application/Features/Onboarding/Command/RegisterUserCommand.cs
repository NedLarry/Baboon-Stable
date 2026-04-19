using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using Zedvance.Services.Identity.Application.Helpers;

namespace Application.Features.Onboarding.Command
{
    public class RegisterUserCommand : IRequest<BaseResponse<RegisterUserCommandResponseDto>>
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }
        public string? BVN { get; set; }
        public string? NIN { get; set; }

        public string PhoneNumber { get; set; }
    }

    public class RegisterUserCommandHandler : IRequestHandler<RegisterUserCommand, BaseResponse<RegisterUserCommandResponseDto>>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        public RegisterUserCommandHandler(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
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
                    BVN = request.BVN,
                    NIN = request.NIN,
                    PhoneNumber = PhoneNumberValidatorHelper.stripNumber(request.PhoneNumber)
                };

                var result = await _userManager.CreateAsync(user, request.Password);
                if (result.Succeeded)
                {
                    Log.Information("User {Email} registered successfully", request.Email);
                    return new BaseResponse<RegisterUserCommandResponseDto>
                    {
                        success = true,
                        message = "User registered successfully. Kindly login with your email.",
                        data = new RegisterUserCommandResponseDto
                        {
                            Email = user.Email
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
    }
}
