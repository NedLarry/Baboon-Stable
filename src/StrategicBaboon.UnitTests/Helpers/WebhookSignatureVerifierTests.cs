using Application.Common.Helpers;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;

namespace StrategicBaboon.UnitTests.Helpers;

/// <summary>
/// This verifier is the only thing standing between the funding callback and the open endpoint
/// it replaced, where anyone could post an account number and an amount and credit any wallet.
/// </summary>
[TestFixture]
public class WebhookSignatureVerifierTests
{
    private const string Secret = "test-shared-secret";
    private const string Body = """{"bankAccountNumber":"9031000001","amount":7500}""";

    private static WebhookSignatureVerifier Verifier(string? secret, bool required = false)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NombaConnection:WebhookSecret"] = secret,
                ["NombaConnection:RequireWebhookSignature"] = required.ToString(),
            })
            .Build();

        return new WebhookSignatureVerifier(configuration);
    }

    private static string Sign(string body, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));

        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(body)));
    }

    [Test]
    public void A_correct_signature_is_accepted()
    {
        Assert.That(Verifier(Secret).IsValid(Body, Sign(Body, Secret)), Is.True);
    }

    [Test]
    public void The_sha256_prefix_some_providers_send_is_tolerated()
    {
        Assert.That(Verifier(Secret).IsValid(Body, $"sha256={Sign(Body, Secret)}"), Is.True);
    }

    [Test]
    public void Case_of_the_hex_digest_does_not_matter()
    {
        Assert.That(Verifier(Secret).IsValid(Body, Sign(Body, Secret).ToLowerInvariant()), Is.True);
    }

    [Test]
    public void A_body_tampered_with_after_signing_is_rejected()
    {
        // The attack this exists to stop: a replayed signature over a rewritten amount.
        var signature = Sign(Body, Secret);
        var tampered = Body.Replace("7500", "9999999");

        Assert.That(Verifier(Secret).IsValid(tampered, signature), Is.False);
    }

    [Test]
    public void A_signature_from_the_wrong_secret_is_rejected()
    {
        Assert.That(Verifier(Secret).IsValid(Body, Sign(Body, "some-other-secret")), Is.False);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("deadbeef")]
    public void A_missing_or_junk_signature_is_rejected(string? signature)
    {
        Assert.That(Verifier(Secret).IsValid(Body, signature), Is.False);
    }

    [Test]
    public void With_no_secret_configured_callbacks_are_waved_through()
    {
        // The documented local-development default. It logs a warning on every call; the flag
        // below is how it is turned off.
        Assert.That(Verifier(secret: null).IsValid(Body, signature: null), Is.True);
    }

    [Test]
    public void With_no_secret_but_signatures_required_it_fails_closed()
    {
        // The setting that has to be on in production: a misconfigured deploy must reject
        // traffic, not accept all of it.
        Assert.Multiple(() =>
        {
            Assert.That(Verifier(secret: null, required: true).IsValid(Body, Sign(Body, Secret)), Is.False);
            Assert.That(Verifier(secret: "", required: true).IsValid(Body, null), Is.False);
        });
    }
}
