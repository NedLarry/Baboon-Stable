using Application.Common.Helpers;
using Application.Features.Accounts.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using System.Text.Json;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    // This controller moves money. It carried no authorization at all, so anyone on the
    // internet could credit any wallet and withdraw from the sub-account.
    [Authorize]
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
        /// Credits a wallet directly, for local testing in place of a real provider callback.
        /// </summary>
        /// <remarks>
        /// Only mapped outside production, and it still requires a signed-in caller who can
        /// credit nobody's wallet but their own. Substitute the real callback and this can go.
        /// </remarks>
        [HttpPost("fund-wallet")]
        public async Task<IActionResult> FundWallet(FundWalletCommand request, [FromServices] IWebHostEnvironment environment)
        {
            if (environment.IsProduction())
            {
                return NotFound();
            }

            var wallet = await _mediatr.Send(new GetMyWalletQuery());

            if (!wallet.success || wallet.data is null)
            {
                return BadRequest(wallet);
            }

            if (!string.Equals(wallet.data.WalletIdentifier, request.BankAccountNumber, StringComparison.Ordinal))
            {
                return BadRequest(new { success = false, message = "You can only fund your own wallet here." });
            }

            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
