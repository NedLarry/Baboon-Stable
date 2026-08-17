using Application.Common.Helpers;
using Application.Emails;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace Application.Services
{
    public interface IEmailVerificationService
    {
        /// <summary>
        /// Issues a token, records the attempt, and emails the link. Sends unconditionally -
        /// used at registration, where the first email is always wanted.
        /// </summary>
        Task<bool> SendAsync(ApplicationUser user, CancellationToken cancellationToken = default);

        /// <summary>
        /// Sends only if <see cref="VerificationEmailSchedule"/> says this address is due another
        /// one. What the five-minute retry job calls. Returns false when nothing was sent.
        /// </summary>
        Task<bool> SendIfDueAsync(ApplicationUser user, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Issues and sends email verification links, and keeps count of how many have gone out.
    /// </summary>
    /// <remarks>
    /// Nothing in the application did this at all before: <c>SendEmailVerificationOtp</c> existed
    /// on the auth manager with its only call site commented out, so no user was ever issued a
    /// token and confirming an address could not succeed for anyone.
    /// </remarks>
    public class EmailVerificationService : IEmailVerificationService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IEmailManager _emailManager;

        public EmailVerificationService(
            UserManager<ApplicationUser> userManager,
            IUnitOfworkRepository unitOfWork,
            IEmailManager emailManager)
        {
            _userManager = userManager;
            _unitOfWork = unitOfWork;
            _emailManager = emailManager;
        }

        public Task<bool> SendAsync(ApplicationUser user, CancellationToken cancellationToken = default) =>
            SendInternalAsync(user, respectSchedule: false, cancellationToken);

        public Task<bool> SendIfDueAsync(ApplicationUser user, CancellationToken cancellationToken = default) =>
            SendInternalAsync(user, respectSchedule: true, cancellationToken);

        private async Task<bool> SendInternalAsync(
            ApplicationUser user, bool respectSchedule, CancellationToken cancellationToken)
        {
            try
            {
                if (await _userManager.IsEmailConfirmedAsync(user))
                {
                    return false;
                }

                var verification = await _unitOfWork.EmailVerificationRepository
                    .GetSingleAsync(v => v.Email == user.Email);

                if (respectSchedule &&
                    verification is not null &&
                    !VerificationEmailSchedule.IsDue(verification.SendCount, verification.LastSentAt, DateTime.UtcNow))
                {
                    return false;
                }

                var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                var now = DateTime.UtcNow;

                // Replaced rather than accumulated: only the newest token is the live one, and a
                // table holding every token ever issued for an address is a liability, not history.
                if (verification is null)
                {
                    verification = new EmailVerification
                    {
                        Email = user.Email!,
                        Token = token,
                        SendCount = 1,
                        LastSentAt = now,
                        CreatedAt = now,
                        ModifiedAt = now,
                    };

                    await _unitOfWork.EmailVerificationRepository.InsertAsync(verification);
                }
                else
                {
                    verification.Token = token;
                    verification.SendCount++;
                    verification.LastSentAt = now;
                    verification.ModifiedAt = now;

                    await _unitOfWork.EmailVerificationRepository.UpdateAsync(verification);
                }

                // Committed before the send. If SMTP throws, the attempt is still counted, so a
                // permanently failing address backs off and eventually stops instead of being
                // retried at full rate forever.
                await _unitOfWork.CommitAsync();

                await _emailManager.SendEmailVerificationToken(token, user);

                Log.Information("Verification email {Attempt} of {Max} sent to {Email}",
                    verification.SendCount, VerificationEmailSchedule.MaximumSends, user.Email);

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
