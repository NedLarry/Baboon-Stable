using Application.Features.Accounts.Queries;
using Application.Features.Onboarding.Command;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AccountsController : ControllerBase
    {
        private readonly ISender _mediatr;
        public AccountsController(ISender mediatr)
        {
            _mediatr = mediatr;
        }


        [HttpPost("Login")]
        public async Task<IActionResult> LoginUser(LoginCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpGet("userId")]
        public async Task<IActionResult> GetAccountDetailsById([FromQuery] string userId)
        {
            var response = await _mediatr.Send(new GetAccountDetailsByIdQuery { UserId = userId });

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpGet("email")]
        public async Task<IActionResult> GetAccountDetailsByEmail([FromQuery] string email)
        {
            var response = await _mediatr.Send(new GetAccountDetailsByEmailQuery { EmailAddress = email});
    
            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpGet("user-dashboard")]
        public async Task<IActionResult> UserDashboard()
        {
            var response = await _mediatr.Send(new GetUserDashboardDetailsQuery {});
    
            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
