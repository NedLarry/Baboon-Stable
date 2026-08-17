using Domain.Persistence.Entities;
using Microsoft.Extensions.Configuration;
using MimeKit;
using MimeKit.Text;
using Serilog;

namespace Application.Emails
{
    public interface IEmailManager
    {
        /// <summary>
        /// Sends the verification email. The token rides in the button's URL, so confirming is
        /// one click rather than copying a code between windows.
        /// </summary>
        Task SendEmailVerificationToken(string token, ApplicationUser user);

        /// <summary>
        /// Sends the password reset email. The button opens the reset page carrying the token;
        /// the page collects the new password.
        /// </summary>
        Task SendPasswordResetToken(string token, ApplicationUser user);

        /// <summary>
        /// Confirms a completed reset. A security notice, so it goes out regardless of any
        /// preference - it is how someone finds out their account was taken over.
        /// </summary>
        Task SendPasswordResetSuccessEmail(ApplicationUser user);
    }

    /// <summary>
    /// Composes the transactional emails and hands them to <see cref="IEmailDispatcher"/>.
    /// </summary>
    /// <remarks>
    /// Each send builds its own <see cref="MimeMessage"/>. The original held one on the instance
    /// and mutated it, so a second send from the same instance appended to the existing To and
    /// From lists and delivered the earlier recipient a copy of the later email.
    /// <para>
    /// Every message goes out as multipart/alternative. The plain-text part is not decoration -
    /// without one, spam filters score the message worse and text-only clients show nothing.
    /// </para>
    /// </remarks>
    public class EmailManager : IEmailManager
    {
        private const int DefaultTokenExpiryHours = 24;

        private readonly IConfiguration _configuration;
        private readonly IEmailTemplateRenderer _renderer;
        private readonly IEmailDispatcher _dispatcher;

        public EmailManager(
            IConfiguration configuration,
            IEmailTemplateRenderer renderer,
            IEmailDispatcher dispatcher)
        {
            _configuration = configuration;
            _renderer = renderer;
            _dispatcher = dispatcher;
        }

        private string BaseUrl => (_configuration["App:BaseUrl"] ?? "http://localhost:5277").TrimEnd('/');

        private string ClientUrl => (_configuration["App:ClientUrl"] ?? BaseUrl).TrimEnd('/');

        private string SupportEmail => _configuration["App:SupportEmail"] ?? "support@eloans.test";

        private int TokenExpiryHours =>
            int.TryParse(_configuration["App:TokenExpiryHours"], out var hours) && hours > 0
                ? hours
                : DefaultTokenExpiryHours;

        public async Task SendEmailVerificationToken(string token, ApplicationUser user)
        {
            // Escaped, not concatenated. Identity tokens are base64 and routinely contain '+'
            // and '/', and an unescaped '+' in a query string decodes as a space - which is
            // exactly how these links fail in a way that looks like an expired token.
            var actionUrl =
                $"{BaseUrl}/api/Onboarding/verify-email" +
                $"?email={Uri.EscapeDataString(user.Email!)}" +
                $"&token={Uri.EscapeDataString(token)}";

            var html = _renderer.Render("EmailVerification.html", new Dictionary<string, string?>
            {
                ["FirstName"] = user.FirstName,
                ["Email"] = user.Email,
                ["ActionUrl"] = actionUrl,
                ["ExpiryHours"] = TokenExpiryHours.ToString(),
                ["SupportEmail"] = SupportEmail,
                ["Year"] = DateTime.UtcNow.Year.ToString(),
            });

            var text =
                $"Hi {user.FirstName},\n\n" +
                $"Confirm your email address to finish setting up your eLoans account:\n\n{actionUrl}\n\n" +
                $"This link expires in {TokenExpiryHours} hours and can only be used once.\n\n" +
                $"Didn't sign up? Ignore this email.\n";

            await SendAsync(user, "Verify your email address", html, text);
        }

        public async Task SendPasswordResetToken(string token, ApplicationUser user)
        {
            // Points at a page, not at the API. Email clients strip <form> and <input>, so the
            // fields cannot live in the message itself - the page behind this link holds them
            // and posts to /api/Onboarding/reset-password.
            var actionUrl =
                $"{ClientUrl}/reset-password.html" +
                $"?email={Uri.EscapeDataString(user.Email!)}" +
                $"&token={Uri.EscapeDataString(token)}";

            var html = _renderer.Render("PasswordReset.html", new Dictionary<string, string?>
            {
                ["FirstName"] = user.FirstName,
                ["Email"] = user.Email,
                ["ActionUrl"] = actionUrl,
                ["ExpiryHours"] = TokenExpiryHours.ToString(),
                ["RequestedAt"] = Timestamp(),
                ["SupportEmail"] = SupportEmail,
                ["Year"] = DateTime.UtcNow.Year.ToString(),
            });

            var text =
                $"Hi {user.FirstName},\n\n" +
                $"A password reset was requested for {user.Email} on {Timestamp()}.\n\n" +
                $"Choose a new password here:\n\n{actionUrl}\n\n" +
                $"This link expires in {TokenExpiryHours} hours and can only be used once.\n" +
                $"Didn't ask for this? Ignore this email and your password stays as it is.\n";

            await SendAsync(user, "Reset your password", html, text);
        }

        public async Task SendPasswordResetSuccessEmail(ApplicationUser user)
        {
            var changedAt = Timestamp();

            var html = _renderer.Render("PasswordResetSuccess.html", new Dictionary<string, string?>
            {
                ["FirstName"] = user.FirstName,
                ["Email"] = user.Email,
                ["ChangedAt"] = changedAt,
                ["SignInUrl"] = $"{ClientUrl}/",
                ["SupportEmail"] = SupportEmail,
                ["Year"] = DateTime.UtcNow.Year.ToString(),
            });

            var text =
                $"Hi {user.FirstName},\n\n" +
                $"The password for your eLoans account ({user.Email}) was changed on {changedAt}.\n\n" +
                $"Sign in: {ClientUrl}/\n\n" +
                $"Wasn't you? Reset your password again straight away and email {SupportEmail}.\n";

            await SendAsync(user, "Your password was changed", html, text);
        }

        private async Task SendAsync(ApplicationUser user, string subject, string html, string text)
        {
            try
            {
                var message = new MimeMessage
                {
                    Subject = subject,
                    Body = new MultipartAlternative
                    {
                        // Order matters: least-rich first. A client picks the last part it can
                        // render, so HTML has to come after plain text or everyone reads the
                        // fallback.
                        new TextPart(TextFormat.Plain) { Text = text },
                        new TextPart(TextFormat.Html) { Text = html },
                    }
                };

                message.From.Add(new MailboxAddress(
                    _configuration["EmailConnection:FromName"],
                    _configuration["EmailConnection:FromEmail"]?.Trim()));

                message.To.Add(new MailboxAddress($"{user.FirstName} {user.LastName}", user.Email));

                await _dispatcher.SendAsync(message);

                Log.Information("Sent {Subject} to {Email}", subject, user.Email);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Could not send {Subject} to {Email}", subject, user.Email);
                throw;
            }
        }

        private static string Timestamp() => DateTime.UtcNow.ToString("d MMMM yyyy 'at' HH:mm 'UTC'");
    }
}
