using Application.Emails;
using Domain.Persistence.Entities;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace StrategicBaboon.UnitTests.Email;

/// <summary>
/// What actually goes in the email: the right recipient, both body parts, and above all a link
/// that survives being put in a URL. None of this was reachable before composition and transport
/// were separated - every method ended in a socket connection.
/// </summary>
[TestFixture]
public class EmailManagerTests
{
    /// <summary>A real Identity-shaped token: base64, so it contains '+' and '/'.</summary>
    private const string Token = "CfDJ8Ka+Qd1n/xNMr8k=";

    private RecordingEmailDispatcher _dispatcher = null!;
    private EmailManager _manager = null!;

    [SetUp]
    public void SetUp()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:BaseUrl"] = "https://api.eloans.test",
                ["App:ClientUrl"] = "https://app.eloans.test",
                ["App:SupportEmail"] = "support@eloans.test",
                ["App:TokenExpiryHours"] = "24",
                ["EmailConnection:FromName"] = "eLoans",
                ["EmailConnection:FromEmail"] = "no-reply@eloans.test",
            })
            .Build();

        _dispatcher = new RecordingEmailDispatcher();
        _manager = new EmailManager(configuration, new EmailTemplateRenderer(), _dispatcher);
    }

    private static ApplicationUser User(string first = "Chidi", string last = "Okeke") => new()
    {
        Id = "user-1",
        FirstName = first,
        LastName = last,
        Email = "chidi@baboon.test",
        UserName = "chidi@baboon.test",
    };

    // ---- addressing and structure --------------------------------------------------------

    [Test]
    public async Task A_verification_email_is_addressed_and_signed_from_configuration()
    {
        await _manager.SendEmailVerificationToken(Token, User());

        var to = _dispatcher.Last.To.Mailboxes.Single();
        var from = _dispatcher.Last.From.Mailboxes.Single();

        Assert.Multiple(() =>
        {
            Assert.That(_dispatcher.Last.Subject, Is.EqualTo("Verify your email address"));
            Assert.That(to.Address, Is.EqualTo("chidi@baboon.test"));
            Assert.That(to.Name, Is.EqualTo("Chidi Okeke"));
            Assert.That(from.Address, Is.EqualTo("no-reply@eloans.test"));
            Assert.That(from.Name, Is.EqualTo("eLoans"));
        });
    }

    [Test]
    public async Task Every_email_carries_both_an_html_and_a_plain_text_part()
    {
        await _manager.SendEmailVerificationToken(Token, User());

        var alternative = _dispatcher.Last.Body as MultipartAlternative;

        Assert.That(alternative, Is.Not.Null, "the body should be multipart/alternative");
        Assert.Multiple(() =>
        {
            // Least-rich first: a client renders the last part it understands, so HTML has to
            // come second or every recipient reads the fallback.
            Assert.That(((TextPart)alternative![0]).ContentType.MediaSubtype, Is.EqualTo("plain"));
            Assert.That(((TextPart)alternative[1]).ContentType.MediaSubtype, Is.EqualTo("html"));
            Assert.That(_dispatcher.LastText, Is.Not.Empty);
            Assert.That(_dispatcher.LastHtml, Does.Contain("<html"));
        });
    }

    [Test]
    public async Task Sending_twice_from_one_instance_does_not_copy_the_first_recipient()
    {
        // The regression this guards: the original held a single MimeMessage on the instance and
        // mutated it, so the second send appended to the existing To list and delivered the
        // earlier recipient someone else's email.
        await _manager.SendEmailVerificationToken(Token, User("Chidi", "Okeke"));
        await _manager.SendEmailVerificationToken(Token, User("Ngozi", "Eze"));

        Assert.That(_dispatcher.Sent, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(_dispatcher.Sent[0].To.Mailboxes.Count(), Is.EqualTo(1));
            Assert.That(_dispatcher.Sent[1].To.Mailboxes.Count(), Is.EqualTo(1));
            Assert.That(_dispatcher.Sent[1].To.Mailboxes.Single().Name, Is.EqualTo("Ngozi Eze"));
            Assert.That(_dispatcher.Sent[1].From.Mailboxes.Count(), Is.EqualTo(1), "From should not accumulate either");
        });
    }

    // ---- the links, which is where these break in practice -------------------------------

    [Test]
    public async Task The_verification_link_points_at_the_api_and_escapes_the_token()
    {
        await _manager.SendEmailVerificationToken(Token, User());

        // '+' unescaped in a query string decodes as a space, and '/' ends the path. Either one
        // turns a valid token into "this link has expired" for the user.
        const string expected =
            "https://api.eloans.test/api/Onboarding/verify-email" +
            "?email=chidi%40baboon.test&token=CfDJ8Ka%2BQd1n%2FxNMr8k%3D";

        Assert.Multiple(() =>
        {
            Assert.That(_dispatcher.LastHtml, Does.Contain(expected));
            Assert.That(_dispatcher.LastText, Does.Contain(expected), "the plain-text part needs a working link too");
            Assert.That(_dispatcher.LastHtml, Does.Not.Contain("token=CfDJ8Ka+Qd1n"));
        });
    }

    [Test]
    public async Task The_reset_link_points_at_the_hosted_page_not_the_api()
    {
        await _manager.SendPasswordResetToken(Token, User());

        // Email clients strip <form> and <input>, so the fields live on a page and the link has
        // to open that page rather than posting to the endpoint.
        const string expected =
            "https://app.eloans.test/reset-password.html" +
            "?email=chidi%40baboon.test&token=CfDJ8Ka%2BQd1n%2FxNMr8k%3D";

        Assert.Multiple(() =>
        {
            Assert.That(_dispatcher.LastHtml, Does.Contain(expected));
            Assert.That(_dispatcher.LastHtml, Does.Not.Contain("/api/Onboarding/reset-password"));
        });
    }

    [Test]
    public async Task ClientUrl_falls_back_to_BaseUrl_when_the_api_serves_the_pages_itself()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:BaseUrl"] = "https://api.eloans.test",
                ["EmailConnection:FromEmail"] = "no-reply@eloans.test",
            })
            .Build();

        var manager = new EmailManager(configuration, new EmailTemplateRenderer(), _dispatcher);

        await manager.SendPasswordResetToken(Token, User());

        Assert.That(_dispatcher.LastHtml, Does.Contain("https://api.eloans.test/reset-password.html"));
    }

    // ---- content -------------------------------------------------------------------------

    [Test]
    public async Task The_buttons_carry_the_agreed_wording()
    {
        await _manager.SendEmailVerificationToken(Token, User());
        Assert.That(_dispatcher.LastHtml, Does.Contain("Click here to verify your email"));

        await _manager.SendPasswordResetToken(Token, User());
        Assert.That(_dispatcher.LastHtml, Does.Contain("Reset Password"));
    }

    [Test]
    public async Task The_stated_expiry_follows_configuration_rather_than_being_hardcoded()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:BaseUrl"] = "https://api.eloans.test",
                ["App:TokenExpiryHours"] = "6",
                ["EmailConnection:FromEmail"] = "no-reply@eloans.test",
            })
            .Build();

        var manager = new EmailManager(configuration, new EmailTemplateRenderer(), _dispatcher);

        await manager.SendEmailVerificationToken(Token, User());

        // Program.cs binds DataProtectionTokenProviderOptions.TokenLifespan to the same setting,
        // so what the email claims and what the token does cannot drift apart.
        Assert.That(_dispatcher.LastHtml, Does.Contain("6 hours"));
    }

    [Test]
    public async Task The_reset_confirmation_names_the_account_and_offers_a_way_back_in()
    {
        await _manager.SendPasswordResetSuccessEmail(User());

        Assert.Multiple(() =>
        {
            Assert.That(_dispatcher.Last.Subject, Is.EqualTo("Your password was changed"));
            Assert.That(_dispatcher.LastHtml, Does.Contain("chidi@baboon.test"));
            Assert.That(_dispatcher.LastHtml, Does.Contain("https://app.eloans.test/"));
            Assert.That(_dispatcher.LastHtml, Does.Contain("Wasn't you?"), "it is a security notice, not a receipt");
        });
    }

    [Test]
    public async Task A_display_name_containing_markup_cannot_reach_the_inbox_as_markup()
    {
        await _manager.SendEmailVerificationToken(Token, User("<script>alert(1)</script>", "Okeke"));

        Assert.Multiple(() =>
        {
            Assert.That(_dispatcher.LastHtml, Does.Not.Contain("<script>alert"));
            Assert.That(_dispatcher.LastHtml, Does.Contain("&lt;script&gt;"));
        });
    }

    [Test]
    public async Task No_template_placeholder_survives_into_a_sent_message()
    {
        await _manager.SendEmailVerificationToken(Token, User());
        Assert.That(_dispatcher.LastHtml, Does.Not.Contain("{{"));

        await _manager.SendPasswordResetToken(Token, User());
        Assert.That(_dispatcher.LastHtml, Does.Not.Contain("{{"));

        await _manager.SendPasswordResetSuccessEmail(User());
        Assert.That(_dispatcher.LastHtml, Does.Not.Contain("{{"));
    }

    // ---- failure --------------------------------------------------------------------------

    [Test]
    public void A_transport_failure_surfaces_to_the_caller()
    {
        // EmailVerificationService counts the attempt before sending precisely so a throw here
        // still backs the address off. That only holds if the throw actually propagates.
        _dispatcher.ThrowOnSend = new InvalidOperationException("smtp is down");

        Assert.That(
            async () => await _manager.SendEmailVerificationToken(Token, User()),
            Throws.InstanceOf<InvalidOperationException>().With.Message.EqualTo("smtp is down"));
    }
}
