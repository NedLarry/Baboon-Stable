using Application.Features.Commands;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class LoanRequestController : ControllerBase
    {
        private readonly ISender _mediatr;

        public LoanRequestController(ISender mediatr)
        {
            _mediatr = mediatr;
        }

        [HttpPost]
        public async Task<IActionResult> LoanRequest(LoanRequestCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
