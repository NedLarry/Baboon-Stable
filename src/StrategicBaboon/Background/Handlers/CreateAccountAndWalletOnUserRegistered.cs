using StrategicBaboon.Background.Services;
using Application.Features.Onboarding.Events;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace StrategicBaboon.Background.Handlers
{
    /// <summary>
    /// Creates the Nomba sub account and the application wallet as soon as a user signs up,
    /// rather than leaving them to wait for the next pass of <see cref="CreateAccountAndWalletJob"/>.
    /// That job stays in place as the reconciliation net for anything this misses.
    /// </summary>
    public class CreateAccountAndWalletOnUserRegistered : INotificationHandler<UserRegisteredEvent>
    {
        private readonly IServiceScopeFactory _serviceScopeFactory;

        public CreateAccountAndWalletOnUserRegistered(IServiceScopeFactory serviceScopeFactory)
        {
            _serviceScopeFactory = serviceScopeFactory;
        }

        public Task Handle(UserRegisteredEvent notification, CancellationToken cancellationToken)
        {
            // Account creation reaches out to Nomba over HTTP, so it runs off the request thread:
            // sign up should not sit behind a third party, and a slow or unreachable Nomba should
            // not hold the response open. The work is fire and forget on purpose - if it never
            // lands, WalletCreated stays false and the background job picks the user up.
            //
            // CancellationToken.None rather than the request token: the request completes before
            // this does, and cancelling on that would abort the work it was started for.
            _ = Task.Run(() => CreateAccountAndWalletAsync(notification), CancellationToken.None);

            return Task.CompletedTask;
        }

        private async Task CreateAccountAndWalletAsync(UserRegisteredEvent notification)
        {
            try
            {
                // A scope of its own: the request scope - and its DbContext - is disposed by the
                // time this runs, which is also why the user is re-read here instead of travelling
                // on the event.
                using var scope = _serviceScopeFactory.CreateScope();

                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var jobService = scope.ServiceProvider.GetRequiredService<IJobService>();

                var user = await userManager.FindByIdAsync(notification.UserId);
                if (user == null)
                {
                    Log.Warning("No user found with id {UserId} while handling {Event}; skipping wallet creation.",
                        notification.UserId, nameof(UserRegisteredEvent));
                    return;
                }

                await jobService.CreateAccoutAndWalletAsync(user);
            }
            catch (Exception ex)
            {
                // Nothing is awaiting this task, so an escaping exception would go unobserved.
                Log.Error(ex, "Error creating the account and wallet for {Email} on {Event}",
                    notification.Email, nameof(UserRegisteredEvent));
            }
        }
    }
}
