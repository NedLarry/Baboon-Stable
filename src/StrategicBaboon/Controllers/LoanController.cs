using Application.Features.Loans.Commands;
using Application.Features.Loans.Queries;
using Domain.Permissions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace StrategicBaboon.Controllers
{
    /// <summary>
    /// Everything to do with loans, split strictly by role.
    /// </summary>
    /// <remarks>
    /// The class-level filter names the two roles rather than using a bare <c>[Authorize]</c>,
    /// which would let any authenticated caller in - including an Admin. Each action then names
    /// the single role it belongs to: a Loaner cannot open or repay a loan, and a Loanee cannot
    /// approve or fund one. Both halves are enforced again in the handlers, because an
    /// attribute is one edit away from being removed.
    /// </remarks>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = Roles.PlatformUsers)]
    public class LoanController : ControllerBase
    {
        private readonly ISender _mediatr;

        public LoanController(ISender mediatr)
        {
            _mediatr = mediatr;
        }

        // ---- borrowing: Loanee only ------------------------------------------------------

        /// <summary>Opens a loan request. Borrowers only.</summary>
        [HttpPost]
        [Authorize(Roles = Roles.Loanee)]
        public async Task<IActionResult> LoanRequest(LoanRequestCommand request)
        {
            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Whether the caller may open a new request, and why not if they may not.</summary>
        [HttpGet("eligibility")]
        [Authorize(Roles = Roles.Loanee)]
        public async Task<IActionResult> Eligibility()
        {
            var response = await _mediatr.Send(new GetLoanEligibilityQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>A borrower paying back, in full or in part.</summary>
        [HttpPost("{id:long}/repay")]
        [Authorize(Roles = Roles.Loanee)]
        public async Task<IActionResult> RepayLoan(long id, RepayLoanCommand request)
        {
            request.LoanId = id;

            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The caller's own loans.</summary>
        [HttpGet("mine")]
        [Authorize(Roles = Roles.Loanee)]
        public async Task<IActionResult> MyLoans([FromQuery] LoanScope scope = LoanScope.All)
        {
            var response = await _mediatr.Send(new GetMyLoansQuery { Scope = scope });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Outstanding loans on or past their payback date - the repayment screen.</summary>
        [HttpGet("due")]
        [Authorize(Roles = Roles.Loanee)]
        public async Task<IActionResult> DueLoans()
        {
            var response = await _mediatr.Send(new GetMyLoansQuery { Scope = LoanScope.Due });

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>Settled loans - the history screen.</summary>
        [HttpGet("history")]
        [Authorize(Roles = Roles.Loanee)]
        public async Task<IActionResult> History()
        {
            var response = await _mediatr.Send(new GetMyLoansQuery { Scope = LoanScope.History });

            return response.success ? Ok(response) : BadRequest(response);
        }

        // ---- lending: Loaner only --------------------------------------------------------

        /// <summary>
        /// Approve and disburse in one call - the single "approve and fund" action a lender
        /// takes. This replaced the accept-then-disburse pair, which has been removed.
        /// </summary>
        [HttpPost("{id:long}/fund")]
        [Authorize(Roles = Roles.Loaner)]
        public async Task<IActionResult> FundLoan(long id, FundLoanCommand request)
        {
            // Bound from the body so the transaction PIN arrives; the id still comes from the
            // route, which is the one the caller cannot contradict.
            request.LoanId = id;

            var response = await _mediatr.Send(request);

            return response.success ? Ok(response) : BadRequest(response);
        }

        /// <summary>The signed-in lender's funded book, with its totals.</summary>
        [HttpGet("funded")]
        [Authorize(Roles = Roles.Loaner)]
        public async Task<IActionResult> FundedLoans()
        {
            var response = await _mediatr.Send(new GetFundedLoansQuery());

            return response.success ? Ok(response) : BadRequest(response);
        }

        // ---- shared ----------------------------------------------------------------------

        /// <summary>
        /// The open loan market. Lenders browse it to find requests; borrowers see what the
        /// market looks like before pricing their own.
        /// </summary>
        [HttpGet("loan-list")]
        public async Task<IActionResult> LoanRequestList()
        {
            var response = await _mediatr.Send(new LoanListQuery { });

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
