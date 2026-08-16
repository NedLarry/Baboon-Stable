using Application.Features.Accounts.Commands;
using Application.Features.Accounts.Queries;
using Application.Features.Onboarding.Command;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    // Everything here is about the caller's own account, so authentication is the default and
    // the two anonymous entry points opt out individually.
    [Authorize]
    public class AccountsController : ControllerBase
    {
        private readonly ISender _mediatr;
        public AccountsController(ISender mediatr)
        {
            _mediatr = mediatr;
        }


        [HttpPost("Login")]
        [AllowAnonymous]
        public async Task<IActionResult> LoginUser(LoginCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Revokes the caller's refresh token so the session cannot be renewed.</summary>
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            var response = await _mediatr.Send(new LogoutCommand());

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

        /// <summary>The caller's own profile.</summary>
        [HttpGet("profile")]
        public async Task<IActionResult> Profile()
        {
            var response = await _mediatr.Send(new GetMyProfileQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Replaces the caller's profile. The identity comes from the token.</summary>
        [HttpPut("profile")]
        public async Task<IActionResult> UpdateProfile(UpdateProfileCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>
        /// Updates single profile fields. Send a flat object of field names to values,
        /// e.g. <c>{ "stateOfResidence": "Lagos" }</c>.
        /// </summary>
        [HttpPatch("profile")]
        public async Task<IActionResult> PatchProfile([FromBody] Dictionary<string, string?> fields)
        {
            var response = await _mediatr.Send(new PatchProfileCommand { Fields = fields ?? new() });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The caller's wallet statement, newest first.</summary>
        [HttpGet("transactions")]
        public async Task<IActionResult> Transactions([FromQuery] int take = 50)
        {
            var response = await _mediatr.Send(new GetMyTransactionsQuery { Take = take });

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
