using Application.Common.Loans;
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

        /// <summary>
        /// Reminds a borrower that a loan is coming due. One template covers all three tiers -
        /// the wording and accent shift with urgency, but the figures and payment details are
        /// identical, and three near-copies would drift apart.
        /// </summary>
        Task SendLoanDueReminder(ApplicationUser user, LoanNoticeModel model);

        /// <summary>Tells a borrower their loan went overdue and their account is restricted.</summary>
        Task SendLoanOverdueNotice(ApplicationUser user, LoanNoticeModel model);

        /// <summary>
        /// Sends the frozen settlement figure once the penalty window has run its course.
        /// </summary>
        Task SendLoanFinalAmountNotice(ApplicationUser user, LoanNoticeModel model);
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


        public async Task SendLoanDueReminder(ApplicationUser user, LoanNoticeModel model)
        {
            var loan = model.Loan;

            // Tone, colour and subject all move together with urgency. Kept in one place so a
            // "due tomorrow" email cannot end up reading like a gentle nudge.
            var (eyebrow, heading, subject, message, accent, preheader) = model.Tier switch
            {
                DueReminderTier.SevenDays => (
                    "Payment reminder",
                    "Your loan is due in 7 days",
                    $"Loan #{loan.Id} is due in 7 days",
                    $"A heads-up: loan #{loan.Id} falls due on {Date(loan.PaybackDate)}. Nothing to do yet if you have the balance ready - this is just so it does not creep up on you.",
                    "#0e6b4f",
                    $"Loan #{loan.Id} is due on {Date(loan.PaybackDate)}."),

                DueReminderTier.ThreeDays => (
                    "Payment due soon",
                    "Your loan is due in 3 days",
                    $"Loan #{loan.Id} is due in 3 days",
                    $"Loan #{loan.Id} falls due on {Date(loan.PaybackDate)}. If your wallet is short, move the money across now so the repayment does not fail on the day.",
                    "#7a5a12",
                    $"Three days until loan #{loan.Id} is due."),

                _ => (
                    "Due tomorrow",
                    "Your loan is due in 24 hours",
                    $"Loan #{loan.Id} is due tomorrow",
                    $"Loan #{loan.Id} is due on {Date(loan.PaybackDate)} at {Time(loan.PaybackDate)} - about 24 hours from now. Make sure the balance is in your wallet: after the due date a late charge of {model.Options.OverDuePercentage}% per working day starts to build, and your account is restricted once it is a day overdue.",
                    "#96291c",
                    $"Loan #{loan.Id} is due in about 24 hours."),
            };

            var html = _renderer.Render("LoanDueReminder.html", new Dictionary<string, string?>
            {
                ["FirstName"] = user.FirstName,
                ["Email"] = user.Email,
                ["Eyebrow"] = eyebrow,
                ["Heading"] = heading,
                ["Preheader"] = preheader,
                ["Message"] = message,
                ["AccentColour"] = accent,
                ["LoanId"] = loan.Id.ToString(),
                ["LoanType"] = loan.LoanType ?? "Loan",
                ["AmountDue"] = Money(loan.OutstandingAmount),
                ["AmountRepaid"] = Money(loan.AmountRepaid),
                ["PaybackDate"] = Date(loan.PaybackDate),
                ["BankName"] = model.BankName,
                ["AccountNumber"] = model.AccountNumber,
                ["AccountName"] = model.AccountName,
                ["ActionUrl"] = $"{ClientUrl}/dashboard/loan-repayment",
                ["SupportEmail"] = SupportEmail,
                ["Year"] = DateTime.UtcNow.Year.ToString(),
            });

            var text =
                $"Hi {user.FirstName},\n\n{message}\n\n" +
                $"Loan #{loan.Id} ({loan.LoanType}) - amount due {Money(loan.OutstandingAmount)}, due {Date(loan.PaybackDate)}.\n\n" +
                $"To pay: transfer to {model.BankName}, account {model.AccountNumber} ({model.AccountName}), " +
                $"then repay from {ClientUrl}/dashboard/loan-repayment\n";

            await SendAsync(user, subject, html, text);
        }

        public async Task SendLoanOverdueNotice(ApplicationUser user, LoanNoticeModel model)
        {
            var loan = model.Loan;

            var html = _renderer.Render("LoanOverdueBlacklist.html", new Dictionary<string, string?>
            {
                ["FirstName"] = user.FirstName,
                ["Email"] = user.Email,
                ["LoanId"] = loan.Id.ToString(),
                ["LoanType"] = loan.LoanType ?? "Loan",
                ["DaysOverdue"] = model.DaysOverdue.ToString(),
                ["PaybackDate"] = Date(loan.PaybackDate),
                ["AmountDue"] = Money(loan.OutstandingAmount),
                ["AmountToPayBack"] = Money(loan.AmountToPayBack),
                ["OverdueCharge"] = Money(loan.OverdueCharge),
                ["AmountRepaid"] = Money(loan.AmountRepaid),
                ["OverDuePercentage"] = model.Options.OverDuePercentage.ToString(),
                ["AccrualWorkingDays"] = model.Options.OverdueAccrualWorkingDays.ToString(),
                ["BankName"] = model.BankName,
                ["AccountNumber"] = model.AccountNumber,
                ["AccountName"] = model.AccountName,
                ["ActionUrl"] = $"{ClientUrl}/dashboard/loan-repayment",
                ["SupportEmail"] = SupportEmail,
                ["Year"] = DateTime.UtcNow.Year.ToString(),
            });

            var text =
                $"Hi {user.FirstName},\n\n" +
                $"Loan #{loan.Id} passed its payback date of {Date(loan.PaybackDate)} and is now {model.DaysOverdue} day(s) overdue. " +
                $"Your account has been blacklisted for overdue repayment and you cannot request a new loan until it is settled.\n\n" +
                $"Balance outstanding: {Money(loan.OutstandingAmount)} " +
                $"(agreed {Money(loan.AmountToPayBack)} + late charge {Money(loan.OverdueCharge)} - repaid {Money(loan.AmountRepaid)}).\n" +
                $"The late charge compounds at {model.Options.OverDuePercentage}% per working day for up to " +
                $"{model.Options.OverdueAccrualWorkingDays} working days.\n\n" +
                $"To pay: transfer to {model.BankName}, account {model.AccountNumber} ({model.AccountName}), " +
                $"then repay from {ClientUrl}/dashboard/loan-repayment\n";

            await SendAsync(user, $"Loan #{loan.Id} is overdue - your account has been restricted", html, text);
        }

        public async Task SendLoanFinalAmountNotice(ApplicationUser user, LoanNoticeModel model)
        {
            var loan = model.Loan;
            var final = Money(loan.OutstandingAmount);

            var html = _renderer.Render("LoanFinalAmount.html", new Dictionary<string, string?>
            {
                ["FirstName"] = user.FirstName,
                ["Email"] = user.Email,
                ["LoanId"] = loan.Id.ToString(),
                ["LoanType"] = loan.LoanType ?? "Loan",
                ["Amount"] = Money(loan.Amount),
                ["PaybackDate"] = Date(loan.PaybackDate),
                ["FinalAmount"] = final,
                ["FinalAmountSetAt"] = Date(loan.FinalAmountSetAt ?? DateTime.UtcNow),
                ["AmountToPayBack"] = Money(loan.AmountToPayBack),
                ["OverdueCharge"] = Money(loan.OverdueCharge),
                ["AmountRepaid"] = Money(loan.AmountRepaid),
                ["OverDuePercentage"] = model.Options.OverDuePercentage.ToString(),
                ["AccrualWorkingDays"] = loan.OverdueAccrualDays.ToString(),
                ["BankName"] = model.BankName,
                ["AccountNumber"] = model.AccountNumber,
                ["AccountName"] = model.AccountName,
                ["ActionUrl"] = $"{ClientUrl}/dashboard/loan-repayment",
                ["SupportEmail"] = SupportEmail,
                ["Year"] = DateTime.UtcNow.Year.ToString(),
            });

            var text =
                $"Hi {user.FirstName},\n\n" +
                $"Loan #{loan.Id} ({loan.LoanType}) of {Money(loan.Amount)}, due {Date(loan.PaybackDate)}, is OVERDUE.\n\n" +
                $"The late charge ran for {loan.OverdueAccrualDays} working days at {model.Options.OverDuePercentage}% per working day and has now stopped. " +
                $"The FINAL AMOUNT TO PAY to close this loan is {final}. It will not increase further.\n\n" +
                $"Made up of: agreed repayment {Money(loan.AmountToPayBack)} + late charge {Money(loan.OverdueCharge)} - already repaid {Money(loan.AmountRepaid)}.\n\n" +
                $"To pay: transfer {final} to {model.BankName}, account {model.AccountNumber} ({model.AccountName}), reference LOAN-{loan.Id}, " +
                $"then repay loan #{loan.Id} in full from {ClientUrl}/dashboard/loan-repayment\n";

            await SendAsync(user, $"Final amount to close loan #{loan.Id}", html, text);
        }

        private static string Money(decimal amount) => amount.ToString("N2");

        private static string Date(DateTime value) => value.ToString("d MMMM yyyy");

        private static string Time(DateTime value) => value.ToString("HH:mm 'UTC'");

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
