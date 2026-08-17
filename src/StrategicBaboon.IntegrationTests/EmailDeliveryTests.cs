using Application.Emails;
using Domain.Persistence.Entities;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace StrategicBaboon.IntegrationTests;

/// <summary>
/// Drives a real SMTP conversation over a loopback socket: template to MimeMessage to MailKit
/// to the wire, parsed back on the far side.
/// </summary>
/// <remarks>
/// The unit tests stop at the composed message. This is the half they cannot reach - transfer
/// encoding, header folding and the connect/authenticate/send/disconnect sequence. A URL with a
/// base64 token in it is exactly the sort of long unbroken string that quoted-printable wraps,
/// so "the link still works after it has been down a socket" is worth proving rather than
/// assuming.
/// </remarks>
[TestFixture]
public class EmailDeliveryTests
{
    private const string Token = "CfDJ8Ka+Qd1n/xNMr8k=";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static ApplicationUser User() => new()
    {
        Id = "user-1",
        FirstName = "Chidi",
        LastName = "Okeke",
        Email = "chidi@baboon.test",
        UserName = "chidi@baboon.test",
    };

    private static EmailManager ManagerFor(int port)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:BaseUrl"] = "https://api.eloans.test",
                ["App:ClientUrl"] = "https://app.eloans.test",
                ["App:SupportEmail"] = "support@eloans.test",
                ["App:TokenExpiryHours"] = "24",
                ["EmailConnection:Host"] = "127.0.0.1",
                ["EmailConnection:Port"] = port.ToString(),
                ["EmailConnection:FromName"] = "eLoans",
                ["EmailConnection:FromEmail"] = "no-reply@eloans.test",
                // No password, so the dispatcher skips AUTH - the fake server offers none.
                ["EmailConnection:SecureSocketOptions"] = "None",
            })
            .Build();

        return new EmailManager(configuration, new EmailTemplateRenderer(), new SmtpEmailDispatcher(configuration));
    }

    private static string HtmlPartOf(MimeMessage message) =>
        message.BodyParts.OfType<TextPart>()
            .First(p => p.ContentType.MediaSubtype.Equals("html", StringComparison.OrdinalIgnoreCase))
            .Text;

    private static string TextPartOf(MimeMessage message) =>
        message.BodyParts.OfType<TextPart>()
            .First(p => p.ContentType.MediaSubtype.Equals("plain", StringComparison.OrdinalIgnoreCase))
            .Text;

    [Test]
    public async Task A_verification_email_survives_the_wire_with_its_link_intact()
    {
        await using var smtp = new FakeSmtpServer();
        smtp.Start();

        await ManagerFor(smtp.Port).SendEmailVerificationToken(Token, User());

        var delivered = await smtp.WaitForMessageAsync(Timeout);

        // ---- envelope, as the server saw it ----
        Assert.Multiple(() =>
        {
            Assert.That(smtp.EnvelopeSender, Is.EqualTo("no-reply@eloans.test"));
            Assert.That(smtp.EnvelopeRecipients, Is.EqualTo(new[] { "chidi@baboon.test" }));
        });

        // ---- headers, after a full serialise and parse round trip ----
        Assert.Multiple(() =>
        {
            Assert.That(delivered.Subject, Is.EqualTo("Verify your email address"));
            Assert.That(delivered.To.Mailboxes.Single().Address, Is.EqualTo("chidi@baboon.test"));
            Assert.That(delivered.To.Mailboxes.Single().Name, Is.EqualTo("Chidi Okeke"));
            Assert.That(delivered.From.Mailboxes.Single().Name, Is.EqualTo("eLoans"));
            Assert.That(delivered.Body, Is.InstanceOf<MultipartAlternative>(), "both parts should reach the recipient");
        });

        // ---- the link, which is the whole point of the email ----
        const string expected =
            "https://api.eloans.test/api/Onboarding/verify-email" +
            "?email=chidi%40baboon.test&token=CfDJ8Ka%2BQd1n%2FxNMr8k%3D";

        var html = HtmlPartOf(delivered);

        Assert.Multiple(() =>
        {
            // Quoted-printable wraps long lines with soft breaks and rewrites '=' as '=3D'.
            // Decoding has to put both back or the recipient clicks a truncated URL.
            Assert.That(html, Does.Contain(expected), "the escaped token must survive transfer encoding");
            Assert.That(TextPartOf(delivered), Does.Contain(expected));
            Assert.That(html, Does.Contain("Click here to verify your email"));
            Assert.That(html, Does.Not.Contain("{{"));
        });
    }

    [Test]
    public async Task A_reset_email_arrives_pointing_at_the_hosted_page()
    {
        await using var smtp = new FakeSmtpServer();
        smtp.Start();

        await ManagerFor(smtp.Port).SendPasswordResetToken(Token, User());

        var delivered = await smtp.WaitForMessageAsync(Timeout);
        var html = HtmlPartOf(delivered);

        Assert.Multiple(() =>
        {
            Assert.That(delivered.Subject, Is.EqualTo("Reset your password"));
            Assert.That(html, Does.Contain(
                "https://app.eloans.test/reset-password.html?email=chidi%40baboon.test&token=CfDJ8Ka%2BQd1n%2FxNMr8k%3D"));
            Assert.That(html, Does.Contain("Reset Password"));
        });
    }

    [Test]
    public void An_unreachable_mail_server_surfaces_rather_than_failing_silently()
    {
        // Nothing is listening on this port. EmailVerificationService counts the attempt before
        // sending so a dead server still backs the address off - which only holds if this throws.
        Assert.That(
            async () => await ManagerFor(port: 9).SendEmailVerificationToken(Token, User()),
            Throws.Exception);
    }
}
