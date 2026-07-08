using Application.Features.Onboarding.Command;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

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

        [HttpPost]
        public async Task<IActionResult> RegisterUser(RegisterUserCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("refresh-token")] 
        [Authorize]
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

        [HttpGet("get-banks")]
        public async Task<IActionResult> GetBanks()
        {
            var response = await _mediatr.Send(new GetBanksQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
