using MediatR;

namespace Application.Features.Onboarding.Events
{
    /// <summary>
    /// Raised once a user has been created and assigned their role. Consumers pick up the
    /// side effects of a sign up - the sub account and wallet, notifications - so that
    /// <see cref="Command.RegisterUserCommandHandler"/> stays responsible only for the account itself.
    /// </summary>
    /// <remarks>
    /// Only the identifiers travel with the event. Consumers may run outside the request scope,
    /// where the <see cref="Domain.Persistence.Entities.ApplicationUser"/> instance tracked by the
    /// request's DbContext is no longer usable, so they re-read the user in a scope of their own.
    /// </remarks>
    public class UserRegisteredEvent : INotification
    {
        public UserRegisteredEvent(string userId, string email)
        {
            UserId = userId;
            Email = email;
        }

        public string UserId { get; }

        public string Email { get; }
    }
}
