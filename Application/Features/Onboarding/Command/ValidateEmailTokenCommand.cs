using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace Application.Features.Onboarding.Command
{
    public class ValidateEmailTokenCommand : IRequest<BaseResponse>
    {
        public string EmailToken { get; set; }
    }

    public class ValidaEmailTokenCommandHandler : IRequestHandler<ValidateEmailTokenCommand, BaseResponse>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUserContext _userContext;
        private readonly IEmailVerificationRepository _emailVerificationRepository;

        public ValidaEmailTokenCommandHandler(UserManager<ApplicationUser> userManager,
            IUserContext userContext,
            IEmailVerificationRepository emailVerificationRepository)
        {
            _userManager = userManager;
            _userContext = userContext;
            _emailVerificationRepository = emailVerificationRepository;
        }

        public async Task<BaseResponse> Handle(ValidateEmailTokenCommand request, CancellationToken cancellationToken)
        {
            try
            {
                string userEmail = _userContext.Email;

                var validatingUser = await _userManager.FindByEmailAsync(userEmail);

                if (validatingUser == null)
                {
                    Log.Error("User email to validate does not exit with email: {@email}", _userContext.Email);

                    return new BaseResponse
                    {
                        success = false,
                        message = "user not found"
                    };
                }

                //TODO: call emailRepository to retrieve the saved token
                var emailVerification = await _emailVerificationRepository.GetSingleAsync(c => c.Email.Equals(userEmail));

                if (emailVerification is null)
                {
                    Log.Information("Email verification does not exist for user with email: {@email}", userEmail);
                    return new BaseResponse
                    {
                        success = false,
                        message = "Email verification not initiated"
                    };
                }

                var result = await _userManager.ConfirmEmailAsync(validatingUser, request.EmailToken);

                if (!result.Succeeded)
                {
                    Log.Information("Token provided does not match token sent :{@provided}, :{@sent}", request.EmailToken, emailVerification.Token);

                    return new BaseResponse
                    {
                        success = false,
                        message = "Invalid token provided"
                    };
                }

                validatingUser.EmailConfirmed = true;
                var emailConfrimationUpdate = await _userManager.UpdateAsync(validatingUser);

                return emailConfrimationUpdate.Succeeded ? new BaseResponse { success = true, message = "Email confirmed, proceed to login" } : new BaseResponse { success = false, message = "an error occured confirming email" };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "an error occured validating email token: {@error}", ex.Message);
                return new BaseResponse
                {
                    success = false,
                    message = "an error occured"
                };
            }
        }
    }
}
