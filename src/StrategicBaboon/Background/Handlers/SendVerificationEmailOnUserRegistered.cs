using Application.Features.Onboarding.Events;
using Application.Services;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace StrategicBaboon.Background.Handlers
{
    /// <summary>
    /// Sends the email verification token when a user signs up.
    /// </summary>
    /// <remarks>
    /// Nothing issued one before, so the registration flow's "Verify" step and
    /// <c>POST /api/Onboarding/verify-email</c> could never succeed. Like the wallet handler
    /// this runs off the request thread: sign-up should not block on an SMTP round trip, and a
    /// user who never receives the email can ask for another through
    /// <c>POST /api/Onboarding/resend-verification</c>.
    /// </remarks>
    public class SendVerificationEmailOnUserRegistered : INotificationHandler<UserRegisteredEvent>
    {
        private readonly IServiceScopeFactory _serviceScopeFactory;

        public SendVerificationEmailOnUserRegistered(IServiceScopeFactory serviceScopeFactory)
        {
            _serviceScopeFactory = serviceScopeFactory;
        }

        public Task Handle(UserRegisteredEvent notification, CancellationToken cancellationToken)
        {
            _ = Task.Run(() => SendAsync(notification), CancellationToken.None);

            return Task.CompletedTask;
        }

        private async Task SendAsync(UserRegisteredEvent notification)
        {
            try
            {
                // Its own scope: the request scope and its DbContext are gone by the time this runs.
                using var scope = _serviceScopeFactory.CreateScope();

                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var verificationService = scope.ServiceProvider.GetRequiredService<IEmailVerificationService>();

                var user = await userManager.FindByIdAsync(notification.UserId);
                if (user is null)
                {
                    Log.Warning("No user found with id {UserId} while sending their verification email", notification.UserId);
                    return;
                }

                await verificationService.SendAsync(user);
            }
            catch (Exception ex)
            {
                // Nothing awaits this task, so an escaping exception would go unobserved.
                Log.Error(ex, "Error sending the verification email for {Email}", notification.Email);
            }
        }
    }
}
