using Application.Features.Onboarding.Queries;
using Application.Emails;
using Application.Features.Onboarding.Command;
using Domain.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StrategicBaboon.Extensions;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OnboardingController : ControllerBase
    {
        private const string TickGlyph = """<path d="M20 6 9 17l-5-5"/>""";
        private const string CrossGlyph = """<circle cx="12" cy="12" r="10"/><path d="M15 9l-6 6M9 9l6 6"/>""";

        private readonly ISender _mediatr;
        private readonly IEmailTemplateRenderer _templateRenderer;
        private readonly IConfiguration _configuration;

        public OnboardingController(
            ISender mediatr,
            IEmailTemplateRenderer templateRenderer,
            IConfiguration configuration)
        {
            _mediatr = mediatr;
            _templateRenderer = templateRenderer;
            _configuration = configuration;
        }

        /// <summary>
        /// Renders the page a verification link lands on. Always 200: the outcome is in the page
        /// the reader sees, and a browser following a link has no use for a 4xx body.
        /// </summary>
        private ContentResult VerificationPage(bool succeeded, string heading, string message)
        {
            var html = _templateRenderer.Render("VerificationResult.html", new Dictionary<string, string?>
            {
                ["State"] = succeeded ? "ok" : "bad",
                ["Glyph"] = succeeded ? TickGlyph : CrossGlyph,
                ["Heading"] = heading,
                ["Message"] = message,
                ["SignInUrl"] = (_configuration["App:ClientUrl"] ?? _configuration["App:BaseUrl"] ?? "/").TrimEnd('/') + "/",
                ["ButtonText"] = succeeded ? "Sign in" : "Back to sign in",
                ["Year"] = DateTime.UtcNow.Year.ToString(),
            });

            return Content(html, "text/html; charset=utf-8");
        }

        // Both routes reach the same action: the client posts to /onboarding/register while the
        // original route was the bare POST. Keeping both means neither side has to move first.
        [HttpPost]
        [HttpPost("register")]
        public async Task<IActionResult> RegisterUser(RegisterUserCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>
        /// Alias for <c>POST /api/Accounts/Login</c>, which is where the client already points.
        /// </summary>
        [HttpPost("login")]
        public async Task<IActionResult> Login(LoginCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("refresh-token")]
        [Authorize(AuthenticationSchemes = AuthSchemes.ExpiredToken)]
        public async Task<IActionResult> RefreshToken(RefreshTokenCommand  request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>
        /// What the "Click here to verify your email" button in the verification email opens.
        /// </summary>
        /// <remarks>
        /// A GET, because a link click is a GET - the token and address ride in the query string
        /// the email built. It answers with a rendered page rather than JSON, since a human in a
        /// browser is on the other end of it, not the Angular client.
        /// </remarks>
        [HttpGet("verify-email")]
        [Produces("text/html")]
        public async Task<IActionResult> VerifyEmailFromLink([FromQuery] string? email, [FromQuery] string? token)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
            {
                return VerificationPage(
                    succeeded: false,
                    heading: "This link isn't complete",
                    message: "It may have been cut in half by your email client. Open the newest verification email and try again.");
            }

            var response = await _mediatr.Send(new ValidateEmailTokenCommand
            {
                EmailAddress = email,
                EmailToken = token,
            });

            return VerificationPage(
                succeeded: response.success,
                heading: response.success ? "Email verified" : "We couldn't verify that link",
                message: response.success
                    ? "Your address is confirmed. You can sign in and finish setting up your account."
                    : $"{response.message} A fresh link is on its way - we resend automatically until you confirm.");
        }

        /// <summary>
        /// The same confirmation, as JSON, for a client that collects the token itself.
        /// </summary>
        [HttpPost("verify-email")]
        public async Task<IActionResult> EmailVerification(ValidateEmailTokenCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword(ResetPasswordCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The provider's directory of banks, for the add-account picker.</summary>
        [HttpGet("get-banks")]
        public async Task<IActionResult> GetBanks()
        {
            var response = await _mediatr.Send(new GetBanksQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Saves a bank account the caller can withdraw to.</summary>
        [HttpPost("add-bank")]
        [Authorize(Roles = Roles.PlatformUsers)]
        public async Task<IActionResult> AddBank(AddBankCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The caller's own saved bank accounts.</summary>
        [HttpGet("my-banks")]
        [Authorize(Roles = Roles.PlatformUsers)]
        public async Task<IActionResult> MyBanks()
        {
            var response = await _mediatr.Send(new GetMyBanksQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
