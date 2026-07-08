using Application.Features.Accounts.Queries;
using Application.Features.Onboarding.Command;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PaymentsController : ControllerBase
    {
        private readonly ISender _mediatr;
        public PaymentsController(ISender mediatr)
        {
            _mediatr = mediatr;
        }

        [HttpPost("transfer-to-bank")]
        public async Task<IActionResult> TransferToBank(TransferToBankCommand request)
        {
            var response = await _mediatr.Send(request);
            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("fund-wallet")]
        public async Task<IActionResult> FundWallet(FundWalletCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
