using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace Application.Features.Loans.Queries
{
    /// <summary>
    /// Backs the apply screen's "can this user make a request" check, which had no endpoint to call.
    /// </summary>
    public class GetLoanEligibilityQuery : IRequest<BaseResponse<LoanEligibilityDto>>
    {
    }

    public class GetLoanEligibilityQueryHandler : IRequestHandler<GetLoanEligibilityQuery, BaseResponse<LoanEligibilityDto>>
    {
        private readonly IUserContext _userContext;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILoanEligibilityService _eligibilityService;

        public GetLoanEligibilityQueryHandler(
            IUserContext userContext,
            UserManager<ApplicationUser> userManager,
            ILoanEligibilityService eligibilityService)
        {
            _userContext = userContext;
            _userManager = userManager;
            _eligibilityService = eligibilityService;
        }

        public async Task<BaseResponse<LoanEligibilityDto>> Handle(GetLoanEligibilityQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(_userContext.UserId);
                if (user is null)
                {
                    return new BaseResponse<LoanEligibilityDto> { success = false, message = "User not found" };
                }

                var eligibility = await _eligibilityService.EvaluateAsync(user, cancellationToken);

                return new BaseResponse<LoanEligibilityDto>
                {
                    success = true,
                    message = eligibility.CanApply
                        ? "You are eligible to request a loan."
                        : "You cannot request a loan right now.",
                    data = eligibility
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetLoanEligibilityQueryHandler: {@error}", ex.Message);

                return new BaseResponse<LoanEligibilityDto>
                {
                    success = false,
                    message = "An error occurred while checking your eligibility"
                };
            }
        }
    }
}
