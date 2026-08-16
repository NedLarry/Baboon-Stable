using Application.EmailManagerr;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace Application.Services
{
    public interface IEmailVerificationService
    {
        /// <summary>
        /// Issues a confirmation token, records it, and emails it to the user. Returns false
        /// when the token could not be sent, so a caller can tell the user to try again.
        /// </summary>
        Task<bool> SendAsync(ApplicationUser user, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Issues and sends email verification tokens.
    /// </summary>
    /// <remarks>
    /// Nothing in the application ever did this. <c>AuthenticationManager.SendEmailVerificationOtp</c>
    /// existed but its only call site was commented out, so no user was ever issued a token and
    /// <c>POST /verify-email</c> could not succeed for anyone. Pulled out of the auth manager
    /// because that version read a private field set by a prior <c>ValidateUser</c> call, which
    /// only works during login - not at registration, and not on a resend.
    /// </remarks>
    public class EmailVerificationService : IEmailVerificationService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly EmailManager _emailManager;

        public EmailVerificationService(
            UserManager<ApplicationUser> userManager,
            IUnitOfworkRepository unitOfWork,
            EmailManager emailManager)
        {
            _userManager = userManager;
            _unitOfWork = unitOfWork;
            _emailManager = emailManager;
        }

        public async Task<bool> SendAsync(ApplicationUser user, CancellationToken cancellationToken = default)
        {
            try
            {
                var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);

                // Replace rather than accumulate: only the newest token is valid, and a table of
                // every token ever issued for an address is a liability, not a history.
                var existing = await _unitOfWork.EmailVerificationRepository.GetSingleAsync(v => v.Email == user.Email);

                if (existing is not null)
                {
                    existing.Token = token;
                    existing.ModifiedAt = DateTime.UtcNow;

                    await _unitOfWork.EmailVerificationRepository.UpdateAsync(existing);
                }
                else
                {
                    await _unitOfWork.EmailVerificationRepository.InsertAsync(new EmailVerification
                    {
                        Email = user.Email,
                        Token = token,
                        CreatedAt = DateTime.UtcNow,
                        ModifiedAt = DateTime.UtcNow,
                    });
                }

                await _unitOfWork.CommitAsync();

                await _emailManager.SendEmailVerificationToken(token, user);

                Log.Information("Verification token issued and sent to {Email}", user.Email);

                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Could not send a verification token to {Email}", user.Email);

                return false;
            }
        }
    }
}
