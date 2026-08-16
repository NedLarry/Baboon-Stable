using Application.Features.Onboarding.Command;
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
        private readonly ISender _mediatr;

        public OnboardingController(ISender mediatr)
        {
            _mediatr = mediatr;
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

        [HttpPost("verify-email")]
        public async Task<IActionResult> EmailVerification(ValidateEmailTokenCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Reissues the verification token for an address that has not confirmed yet.</summary>
        [HttpPost("resend-verification")]
        public async Task<IActionResult> ResendVerification(ResendVerificationCommand request)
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
        [Authorize]
        public async Task<IActionResult> AddBank(AddBankCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The caller's own saved bank accounts.</summary>
        [HttpGet("my-banks")]
        [Authorize]
        public async Task<IActionResult> MyBanks()
        {
            var response = await _mediatr.Send(new GetMyBanksQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
