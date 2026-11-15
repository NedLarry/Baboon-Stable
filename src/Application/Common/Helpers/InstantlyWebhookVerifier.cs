using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace Application.Common.Helpers
{
    /// <summary>An Instantly webhook whose signature has been verified.</summary>
    /// <param name="ModeMatches">
    /// False when the event's test/live mode differs from the configured key's. Such an event is
    /// authentic but must not move money here.
    /// </param>
    public record InstantlyWebhookEvent(string Id, string Type, bool ModeMatches, JsonElement Data);

    public interface IInstantlyWebhookVerifier
    {
        /// <summary>The verified event, or null if the request is not a genuine Instantly delivery.</summary>
        InstantlyWebhookEvent? Verify(string rawBody, string? signatureHeader);
    }

    /// <summary>
    /// Verifies Instantly's <c>Instantly-Signature: t=&lt;unix&gt;,v1=&lt;hex&gt;[,v1=…]</c> header, where
    /// each v1 is HMAC-SHA256(secret, "{t}.{raw body}"). Several v1 values appear while Instantly is
    /// rotating the secret; any one matching is enough.
    /// </summary>
    /// <remarks>
    /// Unlike the Nomba verifier this fails closed: with no <c>InstantlyConnection:WebhookSecret</c>
    /// every delivery is refused, so the endpoint is inert unless Instantly is actually configured.
    /// A signed timestamp older than <c>SignatureToleranceSeconds</c> is refused as a replay.
    /// </remarks>
    public class InstantlyWebhookVerifier : IInstantlyWebhookVerifier
    {
        public const string SignatureHeader = "Instantly-Signature";

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly IConfiguration _configuration;
        private readonly TimeProvider _timeProvider;

        public InstantlyWebhookVerifier(IConfiguration configuration, TimeProvider timeProvider)
        {
            _configuration = configuration;
            _timeProvider = timeProvider;
        }

        public InstantlyWebhookEvent? Verify(string rawBody, string? signatureHeader)
        {
            var section = InstantlyOptions.SectionName;
            var options = new InstantlyOptions
            {
                WebhookSecret = _configuration[$"{section}:WebhookSecret"] ?? string.Empty,
                SecretKey = _configuration[$"{section}:SecretKey"] ?? string.Empty,
                SignatureToleranceSeconds = int.TryParse(_configuration[$"{section}:SignatureToleranceSeconds"], out var seconds)
                    ? seconds
                    : new InstantlyOptions().SignatureToleranceSeconds,
            };

            if (string.IsNullOrWhiteSpace(options.WebhookSecret))
            {
                Log.Error("Instantly webhook refused: {Section}:WebhookSecret is not configured", InstantlyOptions.SectionName);
                return null;
            }

            if (string.IsNullOrWhiteSpace(signatureHeader)
                || !SignatureMatches(signatureHeader, options.WebhookSecret, rawBody, TimeSpan.FromSeconds(options.SignatureToleranceSeconds)))
            {
                Log.Warning("Instantly webhook refused: bad, stale or missing signature");
                return null;
            }

            try
            {
                var envelope = JsonSerializer.Deserialize<Envelope>(rawBody, Json);
                if (envelope is not { Id: { Length: > 0 }, Type: { Length: > 0 } } || envelope.Data.ValueKind != JsonValueKind.Object)
                {
                    Log.Error("Instantly sent a correctly signed webhook without an id, type or data");
                    return null;
                }

                return new InstantlyWebhookEvent(envelope.Id, envelope.Type, envelope.Livemode == options.IsLiveKey, envelope.Data);
            }
            catch (JsonException ex)
            {
                Log.Error(ex, "Instantly sent a correctly signed webhook that is not valid JSON");
                return null;
            }
        }

        private bool SignatureMatches(string header, string secret, string body, TimeSpan tolerance)
        {
            long? timestamp = null;
            var signatures = new List<string>();
            foreach (var part in header.Split(','))
            {
                var kv = part.Trim().Split('=', 2);
                if (kv.Length != 2)
                {
                    continue;
                }

                if (kv[0] == "t" && long.TryParse(kv[1], out var t))
                {
                    timestamp = t;
                }
                else if (kv[0] == "v1")
                {
                    signatures.Add(kv[1]);
                }
            }

            if (timestamp is not { } ts || Math.Abs(_timeProvider.GetUtcNow().ToUnixTimeSeconds() - ts) > tolerance.TotalSeconds)
            {
                return false;
            }

            var expected = Encoding.ASCII.GetBytes(Compute(secret, ts, body));

            // Fixed-time comparison, so response timing reveals nothing about a guessed signature.
            return signatures.Any(s => CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(s)));
        }

        public static string Compute(string secret, long timestamp, string body) =>
            Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")))
                .ToLowerInvariant();

        private sealed record Envelope(string? Id, string? Type, bool Livemode, JsonElement Data);
    }
}
