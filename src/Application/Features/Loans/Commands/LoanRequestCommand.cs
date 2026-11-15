using Application.Common.Behavior;
using Application.Common.Mapping;
using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace Application.Features.Loans.Commands
{
    public class LoanRequestCommand : IRequest<BaseResponse<LoanDetailsDto>>, IAuditableRequest
    {
        public string AuditAction => "Loan.Request";

        public decimal? AuditAmount => Amount;

        /// <summary>At most <see cref="LoanLimits.MaximumRequestAmount"/>.</summary>
        public decimal Amount { get; set; }

        public DateTime PaybackDate { get; set; }

        /// <summary>Principal plus the interest the borrower is offering.</summary>
        public decimal AmountToPayBack { get; set; }

        /// <summary>What the money is for. Collected by the apply form and previously dropped.</summary>
        public string? LoanPurpose { get; set; }

        /// <summary>One of <see cref="LoanTypes.All"/>; tolerant of the client's labels.</summary>
        public string? LoanType { get; set; }
    }

    public class LoanRequestCommandHandler : IRequestHandler<LoanRequestCommand, BaseResponse<LoanDetailsDto>>
    {

        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILoanEligibilityService _eligibilityService;

        public LoanRequestCommandHandler(
            IUnitOfworkRepository unitOfWork,
            IUserContext userContext,
            UserManager<ApplicationUser> userManager,
            ILoanEligibilityService eligibilityService)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
            _userManager = userManager;
            _eligibilityService = eligibilityService;
        }

        public async Task<BaseResponse<LoanDetailsDto>> Handle(LoanRequestCommand request,  CancellationToken cancellationToken)
        {
            try
            {
                var user = await _userManager.FindByIdAsync(_userContext.UserId);
                if (user is null)
                {
                    return new BaseResponse<LoanDetailsDto> { success = false, message = "User not found" };
                }

                // The apply screen asks for eligibility before it renders, but the answer has to
                // be enforced here too - a client check is a courtesy, not a control.
                var eligibility = await _eligibilityService.EvaluateAsync(user, cancellationToken);
                if (!eligibility.CanApply)
                {
                    return new BaseResponse<LoanDetailsDto>
                    {
                        success = false,
                        message = string.Join(" ", eligibility.Reasons)
                    };
                }

                if (request.Amount > eligibility.MaximumAmount)
                {
                    return new BaseResponse<LoanDetailsDto>
                    {
                        success = false,
                        message = $"The most you can request right now is {eligibility.MaximumAmount:N2}."
                    };
                }

                var loanRequest = new LoanRequest
                {
                    Amount = request.Amount,
                    AmountToPayBack = request.AmountToPayBack,
                    PaybackDate = DateTime.SpecifyKind(request.PaybackDate, DateTimeKind.Utc),
                    LoanPurpose = request.LoanPurpose,
                    LoanType = LoanTypes.Normalise(request.LoanType),
                    Status = LoanApprovalStatus.Initiated,
                    UserId = user.Id,
                    InitiatedBy = user.Email,
                    CreatedAt = DateTime.UtcNow,
                    ModifiedAt = DateTime.UtcNow
                };

                await _unitOfWork.LoanRequestRepository.InsertAsync(loanRequest);
                await _unitOfWork.CommitAsync();

                Log.Information("Loan request {LoanId} opened by {Email} for {Amount}",
                    loanRequest.Id, user.Email, loanRequest.Amount);

                return new BaseResponse<LoanDetailsDto>
                {
                    success = true,
                    message = "Loan request processed successfully",
                    data = loanRequest.ToDetailsDto(LoanMappings.FullName(user))
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at LoanRequestCommandHandler: {@error}", ex.Message);

                return new BaseResponse<LoanDetailsDto> { success = false, message = "an error occured" };
            }

        }
    }
}
