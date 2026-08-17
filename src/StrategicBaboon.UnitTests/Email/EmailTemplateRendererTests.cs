using Application.Emails;

namespace StrategicBaboon.UnitTests.Email;

/// <summary>
/// The templates are embedded resources and a user's own first name is substituted into them,
/// so this covers both that they load at all and that the substitution is safe.
/// </summary>
[TestFixture]
public class EmailTemplateRendererTests
{
    private EmailTemplateRenderer _renderer = null!;

    [SetUp]
    public void SetUp() => _renderer = new EmailTemplateRenderer();

    private static Dictionary<string, string?> Values(params (string Key, string? Value)[] overrides)
    {
        var values = new Dictionary<string, string?>
        {
            ["FirstName"] = "Chidi",
            ["Email"] = "chidi@baboon.test",
            ["ActionUrl"] = "https://eloans.test/api/Onboarding/verify-email?email=a%40b.test&token=Xyz%2B123",
            ["ExpiryHours"] = "24",
            ["SupportEmail"] = "support@eloans.test",
            ["RequestedAt"] = "16 August 2026 at 12:00 UTC",
            ["ChangedAt"] = "16 August 2026 at 12:00 UTC",
            ["SignInUrl"] = "https://eloans.test/",
            ["Year"] = "2026",
        };

        foreach (var (key, value) in overrides)
        {
            values[key] = value;
        }

        return values;
    }

    [TestCase("EmailVerification.html")]
    [TestCase("PasswordReset.html")]
    [TestCase("PasswordResetSuccess.html")]
    public void Every_email_template_is_embedded_and_renders(string templateName)
    {
        // Catches the build-level mistake: adding a template and forgetting the EmbeddedResource
        // entry, which would only otherwise surface when a real user tried to register.
        var html = _renderer.Render(templateName, Values());

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("<html"));
            Assert.That(html, Does.Contain("Chidi"));
            Assert.That(html, Does.Not.Contain("{{"), "every placeholder should have been substituted");
        });
    }

    [TestCase("EmailVerification.html", "Click here to verify your email")]
    [TestCase("PasswordReset.html", "Reset Password")]
    public void The_action_button_carries_the_agreed_wording_and_the_link(string templateName, string buttonText)
    {
        var html = _renderer.Render(templateName, Values());

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain(buttonText));
            // Twice: once in the anchor, once in the Outlook VML fallback.
            Assert.That(html.Split("https://eloans.test").Length - 1, Is.GreaterThanOrEqualTo(2),
                "the URL should appear in both the anchor and the VML button");
        });
    }

    [Test]
    public void A_url_is_substituted_verbatim_so_its_query_string_survives()
    {
        var html = _renderer.Render("EmailVerification.html", Values());

        // HTML-encoding the URL would turn & into &amp; and break the token parameter, which is
        // exactly the bug that looks like "the link says my token is invalid".
        Assert.That(html, Does.Contain("?email=a%40b.test&token=Xyz%2B123"));
    }

    [Test]
    public void A_users_own_name_cannot_smuggle_markup_into_someone_elses_inbox()
    {
        var html = _renderer.Render("EmailVerification.html",
            Values(("FirstName", "<script>alert('xss')</script>")));

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Not.Contain("<script>alert"));
            Assert.That(html, Does.Contain("&lt;script&gt;"));
        });
    }

    [Test]
    public void A_missing_value_renders_as_nothing_rather_than_leaving_the_placeholder()
    {
        var html = _renderer.Render("EmailVerification.html", Values(("FirstName", null)));

        Assert.That(html, Does.Not.Contain("{{FirstName}}"));
    }

    [Test]
    public void The_verification_result_page_renders_both_outcomes()
    {
        var ok = _renderer.Render("VerificationResult.html", new Dictionary<string, string?>
        {
            ["State"] = "ok",
            ["Glyph"] = """<path d="M20 6 9 17l-5-5"/>""",
            ["Heading"] = "Email verified",
            ["Message"] = "Your address is confirmed.",
            ["SignInUrl"] = "https://eloans.test/",
            ["ButtonText"] = "Sign in",
            ["Year"] = "2026",
        });

        Assert.Multiple(() =>
        {
            Assert.That(ok, Does.Contain("Email verified"));
            // The glyph is markup this application picks from a fixed pair, so it goes in raw.
            Assert.That(ok, Does.Contain("""<path d="M20 6 9 17l-5-5"/>"""));
            Assert.That(ok, Does.Not.Contain("{{"));
        });
    }

    [Test]
    public void Asking_for_a_template_that_is_not_embedded_fails_loudly()
    {
        Assert.That(
            () => _renderer.Render("NoSuchTemplate.html", Values()),
            Throws.InstanceOf<InvalidOperationException>().With.Message.Contains("NoSuchTemplate.html"));
    }
}
