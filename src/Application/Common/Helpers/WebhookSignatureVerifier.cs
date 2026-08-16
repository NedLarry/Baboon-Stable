using Microsoft.Extensions.Configuration;
using Serilog;
using System.Security.Cryptography;
using System.Text;

namespace Application.Common.Helpers
{
    public interface IWebhookSignatureVerifier
    {
        /// <summary>
        /// True when <paramref name="signature"/> is a valid HMAC-SHA256 of
        /// <paramref name="rawBody"/> under the configured webhook secret.
        /// </summary>
        bool IsValid(string rawBody, string? signature);
    }

    /// <summary>
    /// Verifies that a payment callback really came from the payment provider.
    /// </summary>
    /// <remarks>
    /// The funding endpoint used to be open: anyone could post an account number and an amount
    /// and credit any wallet on the platform. Provider callbacks cannot carry a bearer token,
    /// so a shared-secret signature is what stands in for authentication.
    /// <para>
    /// With <c>NombaConnection:WebhookSecret</c> unset the verifier accepts everything and logs
    /// a warning on every call - that keeps local development and replayed fixtures working
    /// before the real secret exists. Set <c>NombaConnection:RequireWebhookSignature</c> to true
    /// (and do so in production) to make a missing secret fail closed instead.
    /// </para>
    /// </remarks>
    public class WebhookSignatureVerifier : IWebhookSignatureVerifier
    {
        private readonly IConfiguration _configuration;

        public WebhookSignatureVerifier(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public bool IsValid(string rawBody, string? signature)
        {
            var secret = _configuration["NombaConnection:WebhookSecret"];
            var required = bool.TryParse(_configuration["NombaConnection:RequireWebhookSignature"], out var flag) && flag;

            if (string.IsNullOrWhiteSpace(secret))
            {
                if (required)
                {
                    Log.Error("Webhook rejected: NombaConnection:WebhookSecret is not configured and signatures are required.");
                    return false;
                }

                Log.Warning("Webhook signature not verified - NombaConnection:WebhookSecret is not configured. " +
                            "Set it, and RequireWebhookSignature, before this runs anywhere real.");
                return true;
            }

            if (string.IsNullOrWhiteSpace(signature))
            {
                Log.Warning("Webhook rejected: no signature header on the request.");
                return false;
            }

            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var computed = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody)));

            // Fixed-time comparison: a plain string equality leaks, byte by byte, how much of a
            // guessed signature was right.
            var provided = signature.Trim().Replace("sha256=", string.Empty, StringComparison.OrdinalIgnoreCase);

            var matches = CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(computed.ToUpperInvariant()),
                Encoding.UTF8.GetBytes(provided.ToUpperInvariant()));

            if (!matches)
            {
                Log.Warning("Webhook rejected: signature did not match.");
            }

            return matches;
        }
    }
}
