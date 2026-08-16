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

        /// <summary>Whether the caller may open a new request, and why not if they may not.</summary>
        [HttpGet("eligibility")]
        public async Task<IActionResult> Eligibility()
        {
            var response = await _mediatr.Send(new GetLoanEligibilityQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("accept-loan-request")]
        public async Task<IActionResult> ApproveLoan(ApproveLoanCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>
        /// Approve and disburse in one call - what the marketplace's single "approve and fund"
        /// button needs. Prefer this over the accept-then-disburse pair.
        /// </summary>
        [HttpPost("{id:long}/fund")]
        public async Task<IActionResult> FundLoan(long id)
        {
            var response = await _mediatr.Send(new FundLoanCommand { LoanId = id });

            return response.success ? Ok(response) : BadRequest(response);
        }

        [HttpPost("disburse-to-wallet")]
        public async Task<IActionResult> DisburseLoan(DisburseLoanCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>A borrower paying back, in full or in part.</summary>
        [HttpPost("{id:long}/repay")]
        public async Task<IActionResult> RepayLoan(long id, RepayLoanCommand request)
        {
            request.LoanId = id;

            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>
        /// The open loan market. Requires a signed-in caller: it used to be anonymous while
        /// projecting every borrower's email address.
        /// </summary>
        [HttpGet("loan-list")]
        public async Task<IActionResult> LoanRequestList()
        {
            var response = await _mediatr.Send(new LoanListQuery { });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The caller's own loans.</summary>
        [HttpGet("mine")]
        public async Task<IActionResult> MyLoans([FromQuery] LoanScope scope = LoanScope.All)
        {
            var response = await _mediatr.Send(new GetMyLoansQuery { Scope = scope });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Outstanding loans on or past their payback date - the repayment screen.</summary>
        [HttpGet("due")]
        public async Task<IActionResult> DueLoans()
        {
            var response = await _mediatr.Send(new GetMyLoansQuery { Scope = LoanScope.Due });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Settled loans - the history screen.</summary>
        [HttpGet("history")]
        public async Task<IActionResult> History()
        {
            var response = await _mediatr.Send(new GetMyLoansQuery { Scope = LoanScope.History });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The signed-in lender's funded book, with its totals.</summary>
        [HttpGet("funded")]
        public async Task<IActionResult> FundedLoans()
        {
            var response = await _mediatr.Send(new GetFundedLoansQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>One loan, visible only to the borrower and the lender who funded it.</summary>
        [HttpGet("{id:long}")]
        public async Task<IActionResult> LoanById(long id)
        {
            var response = await _mediatr.Send(new GetLoanByIdQuery { LoanId = id });

            return response.success ? Ok(response) : BadRequest(response);
        }
    }
}
