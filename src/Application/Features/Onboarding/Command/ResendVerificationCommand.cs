using Application.Services;
using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using System.ComponentModel.DataAnnotations;

namespace Application.Features.Onboarding.Command
{
    /// <summary>
    /// Reissues the email verification token. Backs the "resend code" action on the verify
    /// screen, and is the recovery path for anyone who registered before tokens were sent at all.
    /// </summary>
    public class ResendVerificationCommand : IRequest<BaseResponse>
    {
        [EmailAddress]
        public string EmailAddress { get; set; }
    }

    public class ResendVerificationCommandHandler : IRequestHandler<ResendVerificationCommand, BaseResponse>
    {
        private const string NeutralMessage =
            "If that email address is registered and unverified, a new code is on its way.";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailVerificationService _emailVerificationService;

        public ResendVerificationCommandHandler(
            UserManager<ApplicationUser> userManager,
            IEmailVerificationService emailVerificationService)
        {
            _userManager = userManager;
            _emailVerificationService = emailVerificationService;
        }

        public async Task<BaseResponse> Handle(ResendVerificationCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var user = await _userManager.FindByEmailAsync(request.EmailAddress);

                // Unauthenticated endpoint, so the answer is the same either way - a distinct
                // "no such user" turns this into a way to enumerate who has an account here.
                if (user is null)
                {
                    Log.Information("Resend requested for an address with no account");

                    return new BaseResponse { success = true, message = NeutralMessage };
                }

                if (user.EmailConfirmed)
                {
                    return new BaseResponse { success = true, message = "That email address is already verified. You can sign in." };
                }

                await _emailVerificationService.SendAsync(user, cancellationToken);

                return new BaseResponse { success = true, message = NeutralMessage };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at ResendVerificationCommandHandler: {@error}", ex.Message);

                return new BaseResponse { success = false, message = "An error occurred while resending your code" };
            }
        }
    }
}
