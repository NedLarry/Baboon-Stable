using Application.Features.Onboarding.Command;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AccountController : ControllerBase
    {
        private readonly ISender _mediatr;

        public AccountController(ISender mediatr)
        {
            _mediatr = mediatr;
        }

        [HttpPost]
        public async Task<IActionResult> RegisterUser(RegisterUserCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("Login")]
        public async Task<IActionResult> LoginUser(LoginCommand request)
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
    }
}
