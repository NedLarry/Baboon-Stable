using System.Text.Json;
using Application.Common.Helpers;
using Microsoft.Extensions.Configuration;

namespace StrategicBaboon.UnitTests.Instantly;

/// <summary>
/// The Instantly webhook is an anonymous endpoint that credits wallets; its signature check is
/// the only thing standing between a forged POST and free money.
/// </summary>
[TestFixture]
public class InstantlyWebhookVerifierTests
{
    private const string Secret = "whsec_unit-test";
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private static InstantlyWebhookVerifier Verifier(string? secret = Secret, string key = "sk_test_unit") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InstantlyConnection:WebhookSecret"] = secret,
                ["InstantlyConnection:SecretKey"] = key,
            }).Build(),
            new FixedTime(Now));

    private static string Body(bool livemode = false) => JsonSerializer.Serialize(new
    {
        id = "evt_1", type = "virtual_account.credited", createdAt = Now, livemode,
        data = new { accountNumber = "9031000001", amount = 500_000, sessionId = "S1" },
    });

    private static string Sign(string body, DateTimeOffset at, params string[] secrets)
    {
        var t = at.ToUnixTimeSeconds();
        return $"t={t}," + string.Join(',', secrets.Select(s => $"v1={InstantlyWebhookVerifier.Compute(s, t, body)}"));
    }

    [Test]
    public void A_correctly_signed_delivery_is_accepted()
    {
        var body = Body();

        var webhook = Verifier().Verify(body, Sign(body, Now, Secret));

        Assert.That(webhook, Is.Not.Null);
        Assert.That(webhook!.Type, Is.EqualTo("virtual_account.credited"));
        Assert.That(webhook.ModeMatches, Is.True);
        Assert.That(webhook.Data.GetProperty("amount").GetInt64(), Is.EqualTo(500_000));
    }

    [Test]
    public void A_body_changed_after_signing_is_refused()
    {
        var body = Body();
        var header = Sign(body, Now, Secret);

        Assert.That(Verifier().Verify(body.Replace("500000", "50000000"), header), Is.Null);
    }

    [Test]
    public void A_signature_made_with_another_secret_is_refused()
    {
        var body = Body();

        Assert.That(Verifier().Verify(body, Sign(body, Now, "whsec_attacker")), Is.Null);
    }

    [Test]
    public void An_old_delivery_replayed_later_is_refused()
    {
        var body = Body();

        Assert.That(Verifier().Verify(body, Sign(body, Now.AddMinutes(-6), Secret)), Is.Null);
    }

    [Test]
    public void During_a_secret_rotation_either_signature_is_enough()
    {
        var body = Body();

        Assert.That(Verifier().Verify(body, Sign(body, Now, "whsec_new", Secret)), Is.Not.Null);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("t=1,v1=deadbeef")]
    public void A_missing_or_junk_header_is_refused(string? header) =>
        Assert.That(Verifier().Verify(Body(), header), Is.Null);

    // Unlike the Nomba verifier: with Instantly not configured, the endpoint accepts nothing.
    [TestCase(null)]
    [TestCase("")]
    public void With_no_secret_configured_everything_is_refused(string? secret)
    {
        var body = Body();

        Assert.That(Verifier(secret).Verify(body, Sign(body, Now, "")), Is.Null);
    }

    [Test]
    public void An_event_from_the_other_mode_is_flagged()
    {
        var body = Body(livemode: true);

        Assert.That(Verifier().Verify(body, Sign(body, Now, Secret))!.ModeMatches, Is.False);
        Assert.That(Verifier(key: "sk_live_unit").Verify(body, Sign(body, Now, Secret))!.ModeMatches, Is.True);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
