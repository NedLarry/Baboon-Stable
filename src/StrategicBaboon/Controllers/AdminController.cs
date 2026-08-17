using Application.Features.Admin.Queries;
using Domain.Enums;
using Domain.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = Roles.Admin)]
    public class AdminController : ControllerBase
    {
        private readonly ISender _mediatr;

        public AdminController(ISender mediatr)
        {
            _mediatr = mediatr;
        }

        [HttpGet("users")]
        public async Task<IActionResult> GetUsers()
        {
            var response = await _mediatr.Send(new GetUsersQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpGet("wallets")]
        public async Task<IActionResult> GetWallets()
        {
            var response = await _mediatr.Send(new GetWalletsQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpGet("loans")]
        public async Task<IActionResult> GetLoans([FromQuery] LoanApprovalStatus? status)
        {
            var response = await _mediatr.Send(new GetLoansQuery { Status = status });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>
        /// The audit trail, filtered and paged. Reading it is itself audited.
        /// </summary>
        [HttpGet("audit-trail")]
        public async Task<IActionResult> GetAuditTrail([FromQuery] GetAuditTrailQuery query)
        {
            var response = await _mediatr.Send(query);

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
