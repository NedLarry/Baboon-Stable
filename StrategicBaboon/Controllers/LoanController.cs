using Application.Features.Commands;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    //[Authorize]
    public class LoanController : ControllerBase
    {
        private readonly ISender _mediatr;

        public LoanController(ISender mediatr)
        {
            _mediatr = mediatr;
        }

        [HttpPost]
        public async Task<IActionResult> LoanRequest(LoanRequestCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }
         
        [HttpPost("accept-loan-request")]
        public async Task<IActionResult> ApproveLoan(ApproveLoanCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }


        [HttpPost("disburse-to-wallet")]
        public async Task<IActionResult> DisburseLoan(DisburseLoanCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpGet("loan-list")]
        [AllowAnonymous]
        public async Task<IActionResult> LoanRequestList()
        {
            var response = await _mediatr.Send(new LoanListQuery { });

            return response.success ? Ok(response) : BadRequest(response);
        }

    }
}
