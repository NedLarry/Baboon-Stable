using Domain.Dtos;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;
using System.ComponentModel.DataAnnotations;

namespace Application.Features.Onboarding.Command
{
    public class ValidateEmailTokenCommand : IRequest<BaseResponse>
    {
        [EmailAddress]
        public string EmailAddress { get; set; }

        public string EmailToken { get; set; }
    }

    public class ValidaEmailTokenCommandHandler : IRequestHandler<ValidateEmailTokenCommand, BaseResponse>
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUnitOfworkRepository _unitOfWork;

        public ValidaEmailTokenCommandHandler(
            UserManager<ApplicationUser> userManager,
            IUnitOfworkRepository unitOfWork)
        {
            _userManager = userManager;
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResponse> Handle(ValidateEmailTokenCommand request, CancellationToken cancellationToken)
        {
            try
            {
                var validatingUser = await _userManager.FindByEmailAsync(request.EmailAddress);

                if (validatingUser == null)
                {
                    Log.Error("User email to validate does not exit with email: {@email}", request.EmailAddress);

                    return new BaseResponse
                    {
                        success = false,
                        message = "user not found"
                    };
                }

                // Idempotent on purpose. The link is a GET, and corporate mail gateways routinely
                // fetch URLs in email to scan them - so the token can be spent before the user
                // ever clicks. Treating an already-confirmed address as success means the human
                // still lands on "you're verified" rather than on an error they cannot act on.
                if (await _userManager.IsEmailConfirmedAsync(validatingUser))
                {
                    return new BaseResponse { success = true, message = "Email already confirmed, proceed to login" };
                }

                var result = await _userManager.ConfirmEmailAsync(validatingUser, request.EmailToken);

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                    Log.Information("Email confirmation rejected for {Email}: {Errors}", request.EmailAddress, errors);

                    return new BaseResponse
                    {
                        success = false,
                        message = "That link is invalid or has expired."
                    };
                }

                // ConfirmEmailAsync persists the user itself. The verification row is stamped so
                // the retry job stops considering this address.
                var verification = await _unitOfWork.EmailVerificationRepository
                    .GetSingleAsync(v => v.Email == validatingUser.Email);

                if (verification is not null)
                {
                    verification.ConfirmedAt = DateTime.UtcNow;
                    verification.ModifiedAt = DateTime.UtcNow;

                    await _unitOfWork.EmailVerificationRepository.UpdateAsync(verification);
                    await _unitOfWork.CommitAsync();
                }

                Log.Information("Email confirmed for {Email}", validatingUser.Email);

                return new BaseResponse { success = true, message = "Email confirmed, proceed to login" };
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
