using Application.Features.Onboarding.Queries;
using Application.Features.UserProfile.Commands;
using Application.Features.UserProfile.Queries;
using Application.Features.Onboarding.Command;
using Domain.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    // Everything here is about the caller's own account, so authentication is the default and
    // the anonymous entry points opt out individually. Admins reach Login, Logout and their own
    // profile; the wallet, PIN and dashboard actions below name the transacting roles, because
    // an administrator has none of those things.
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
        [Authorize(Roles = Roles.PlatformUsers)]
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

        /// <summary>
        /// Whether the caller has a transaction PIN. The client calls this after registration
        /// to decide whether to route to the set-up screen.
        /// </summary>
        [HttpGet("transaction-pin")]
        [Authorize(Roles = Roles.PlatformUsers)]
        public async Task<IActionResult> TransactionPinStatus()
        {
            var response = await _mediatr.Send(new GetTransactionPinStatusQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Creates the transaction PIN. Only works when one is not already set.</summary>
        [HttpPost("transaction-pin")]
        [Authorize(Roles = Roles.PlatformUsers)]
        public async Task<IActionResult> SetTransactionPin(SetTransactionPinCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Changes it. Requires the current PIN.</summary>
        [HttpPut("transaction-pin")]
        [Authorize(Roles = Roles.PlatformUsers)]
        public async Task<IActionResult> ChangeTransactionPin(ChangeTransactionPinCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The caller's wallet statement, newest first.</summary>
        [HttpGet("transactions")]
        [Authorize(Roles = Roles.PlatformUsers)]
        public async Task<IActionResult> Transactions([FromQuery] int take = 50)
        {
            var response = await _mediatr.Send(new GetMyTransactionsQuery { Take = take });

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
