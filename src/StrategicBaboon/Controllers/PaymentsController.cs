using Application.Common.Helpers;
using Application.Features.Loans.Commands;
using Application.Features.Loans.Queries;
using Domain.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.Features.UserProfile.Queries;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    // This controller moves money. It carried no authorization at all, so anyone on the
    // internet could credit any wallet and withdraw from the sub-account. Naming the two
    // transacting roles rather than a bare [Authorize] also keeps Admin out: back-office staff
    // have no wallet and no business moving anyone's money.
    [Authorize(Roles = Roles.PlatformUsers)]
    public class PaymentsController : ControllerBase
    {
        /// <summary>Header the provider signs the raw callback body with.</summary>
        private const string SignatureHeader = "X-Nomba-Signature";

        private readonly ISender _mediatr;
        private readonly IWebhookSignatureVerifier _signatureVerifier;

        public PaymentsController(ISender mediatr, IWebhookSignatureVerifier signatureVerifier)
        {
            _mediatr = mediatr;
            _signatureVerifier = signatureVerifier;
        }

        /// <summary>The caller's own wallet: balance plus the virtual account to pay into.</summary>
        [HttpGet("wallet")]
        public async Task<IActionResult> Wallet()
        {
            var response = await _mediatr.Send(new GetMyWalletQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Withdraws from the caller's wallet to one of their saved bank accounts.</summary>
        [HttpPost("transfer-to-bank")]
        public async Task<IActionResult> TransferToBank(TransferToBankCommand request)
        {
            var response = await _mediatr.Send(request);
            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>
        /// Payment provider callback: money has landed on a user's virtual account.
        /// </summary>
        /// <remarks>
        /// Anonymous because a provider cannot present a bearer token, but not unauthenticated -
        /// the raw body is checked against an HMAC signature before anything is credited. This
        /// replaces the open <c>fund-wallet</c> endpoint, which credited any wallet on request.
        /// The handler is idempotent on the provider's reference, because providers retry.
        /// </remarks>
        [HttpPost("webhooks/nomba")]
        [AllowAnonymous]
        public async Task<IActionResult> NombaWebhook()
        {
            // Read the body as text: the signature is over the exact bytes sent, so a model-bound
            // object that has been through a serializer round trip cannot be verified.
            using var reader = new StreamReader(Request.Body);
            var rawBody = await reader.ReadToEndAsync();

            var signature = Request.Headers[SignatureHeader].FirstOrDefault();

            if (!_signatureVerifier.IsValid(rawBody, signature))
            {
                Log.Warning("Rejected a Nomba callback with a bad or missing signature");

                return Unauthorized(new { success = false, message = "Invalid signature." });
            }

            FundWalletCommand? command;

            try
            {
                command = JsonSerializer.Deserialize<FundWalletCommand>(rawBody, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch (JsonException ex)
            {
                Log.Warning(ex, "Could not read the Nomba callback body");

                return BadRequest(new { success = false, message = "Malformed callback body." });
            }

            if (command is null || string.IsNullOrWhiteSpace(command.BankAccountNumber))
            {
                return BadRequest(new { success = false, message = "Callback did not name an account." });
            }

            var response = await _mediatr.Send(command);

            // Providers retry anything that is not a 2xx. A wallet we do not recognise will
            // never become one we do, so it is acknowledged rather than retried forever.
            return Ok(response);
        }

        /// <summary>
        /// Instantly's callbacks: money landing on a user's virtual account, and the outcome of a
        /// withdrawal Instantly accepted earlier.
        /// </summary>
        /// <remarks>
        /// Anonymous for the same reason as the Nomba callback, and verified the same way - but
        /// against Instantly's timestamped signature over the raw body, and failing closed when
        /// no Instantly secret is configured. Every handler underneath is idempotent, because
        /// Instantly delivers at least once. A 2xx stops Instantly retrying; a 503 asks it to try
        /// again later (it retries for about three days), which is right for anything that may
        /// resolve itself - a wallet not created yet, a concurrent update.
        /// </remarks>
        [HttpPost("webhooks/instantly")]
        [AllowAnonymous]
        public async Task<IActionResult> InstantlyWebhook(
            [FromServices] IInstantlyWebhookVerifier verifier, CancellationToken cancellationToken)
        {
            using var reader = new StreamReader(Request.Body);
            var rawBody = await reader.ReadToEndAsync(cancellationToken);

            var webhook = verifier.Verify(rawBody, Request.Headers[InstantlyWebhookVerifier.SignatureHeader].FirstOrDefault());
            if (webhook is null)
            {
                return Unauthorized(new { success = false, message = "Invalid signature." });
            }

            // Authentic, but from the other mode (a test event at a live deployment, or the
            // reverse). Acknowledged so it is not retried, and nothing moves.
            if (!webhook.ModeMatches)
            {
                Log.Warning("Ignoring Instantly event {EventId} ({Type}) from the other mode", webhook.Id, webhook.Type);
                return Ok(new { success = true, message = "Ignored: other mode." });
            }

            switch (webhook.Type)
            {
                case "virtual_account.credited":
                {
                    // The interbank session id is the payment's identity; it is what makes a
                    // repeated delivery a no-op in FundWalletCommand. The gross amount is
                    // credited - the platform bears Instantly's collection fee.
                    var credit = await _mediatr.Send(new FundWalletCommand
                    {
                        BankAccountNumber = Text(webhook.Data, "accountNumber") ?? string.Empty,
                        Amount = Kobo(webhook.Data, "amount") / 100m,
                        Reference = Text(webhook.Data, "sessionId"),
                        Narration = Text(webhook.Data, "narration")
                                    ?? $"Bank transfer from {Text(webhook.Data, "senderName") ?? "a bank account"}",
                    }, cancellationToken);

                    return credit.success ? Ok(credit) : StatusCode(StatusCodes.Status503ServiceUnavailable, credit);
                }

                case "transfer.failed":
                {
                    var reversal = await _mediatr.Send(new ReverseWithdrawalCommand
                    {
                        Reference = Text(webhook.Data, "reference") ?? string.Empty,
                        Reason = Text(webhook.Data, "failureReason"),
                        Amount = Kobo(webhook.Data, "amount") / 100m,
                    }, cancellationToken);

                    // A withdrawal that does not exist here never will; acknowledge it.
                    return reversal.success || reversal.message == ReverseWithdrawalCommandHandler.UnknownWithdrawal
                        ? Ok(reversal)
                        : StatusCode(StatusCodes.Status503ServiceUnavailable, reversal);
                }

                case "transfer.success":
                    Log.Information("Instantly confirmed withdrawal {Reference} reached the bank", Text(webhook.Data, "reference"));
                    return Ok(new { success = true, message = "Withdrawal confirmed." });

                default:
                    return Ok(new { success = true, message = $"Ignored: {webhook.Type}." });
            }

            static string? Text(JsonElement data, string name) =>
                data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

            static long Kobo(JsonElement data, string name) =>
                data.TryGetProperty(name, out var value) && value.TryGetInt64(out var kobo) ? kobo : 0;
        }

        /// <summary>
        /// Fires a signed provider callback at this instance, as Nomba would.
        /// </summary>
        /// <remarks>
        /// The point of routing back through the real endpoint rather than calling the handler
        /// directly is that everything downstream of it gets exercised locally: the signature is
        /// computed with the configured secret and actually verified, and the idempotency check
        /// on the reference actually runs. Calling the handler would skip both and prove nothing
        /// about the path that will run in production.
        /// <para>Not mapped in production. Substitute a real Nomba callback and delete this.</para>
        /// </remarks>
        [HttpPost("webhooks/nomba/simulate")]
        public async Task<IActionResult> SimulateNombaWebhook(
            SimulateWebhookRequest request,
            [FromServices] IWebHostEnvironment environment,
            [FromServices] IConfiguration configuration,
            [FromServices] IHttpClientFactory httpClientFactory)
        {
            if (environment.IsProduction())
            {
                return NotFound();
            }

            var payload = JsonSerializer.Serialize(new
            {
                bankAccountNumber = request.BankAccountNumber,
                amount = request.Amount,
                reference = request.Reference ?? $"SIM-{Guid.NewGuid():N}"[..20],
                narration = request.Narration ?? "Simulated provider credit",
            });

            var client = httpClientFactory.CreateClient();
            var message = new HttpRequestMessage(
                HttpMethod.Post, $"{Request.Scheme}://{Request.Host}/api/Payments/webhooks/nomba")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };

            // Signed with the same secret the verifier reads, so the callback is accepted exactly
            // as a real one would be. With no secret configured the verifier waves it through.
            var secret = configuration["NombaConnection:WebhookSecret"];

            if (!string.IsNullOrWhiteSpace(secret))
            {
                using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
                message.Headers.Add(SignatureHeader,
                    Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))));
            }

            var response = await client.SendAsync(message);

            return new ContentResult
            {
                StatusCode = (int)response.StatusCode,
                Content = await response.Content.ReadAsStringAsync(),
                ContentType = "application/json",
            };
        }

        /// <summary>
        /// Credits the caller's own wallet, confirmed with their transaction PIN.
        /// </summary>
        /// <remarks>
        /// Stands in for a real provider callback while testing. The wallet is resolved from the
        /// caller's identity rather than the request body, so it can only ever credit their own.
        /// Not mapped in production.
        /// </remarks>
        [HttpPost("fund-wallet")]
        public async Task<IActionResult> FundWallet(FundMyWalletCommand request, [FromServices] IWebHostEnvironment environment)
        {
            if (environment.IsProduction())
            {
                return NotFound();
            }

            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }
    }

    /// <summary>Body for the local webhook simulator.</summary>
    public class SimulateWebhookRequest
    {
        /// <summary>The virtual account the money supposedly landed on.</summary>
        public string BankAccountNumber { get; set; } = string.Empty;

        public decimal Amount { get; set; }

        /// <summary>Reuse one to prove the idempotency check refuses a replay.</summary>
        public string? Reference { get; set; }

        public string? Narration { get; set; }
    }
}
