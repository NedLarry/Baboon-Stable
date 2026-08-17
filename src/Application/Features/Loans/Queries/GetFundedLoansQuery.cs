using Application.Common.Mapping;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Loans.Queries
{
    /// <summary>
    /// A lender's funded book. The overview screen renders FundedLoans, TotalDisbursed and
    /// OutstandingToCollect, and there was no read model behind any of them.
    /// </summary>
    public class GetFundedLoansQuery : IRequest<BaseResponse<FundedLoanSummaryDto>>
    {
    }

    public class FundedLoanSummaryDto
    {
        public FundedLoanDto[] FundedLoans { get; set; } = Array.Empty<FundedLoanDto>();

        public decimal TotalDisbursed { get; set; }

        public decimal OutstandingToCollect { get; set; }

        public decimal TotalCollected { get; set; }

        public int ActiveCount { get; set; }
    }

    public class GetFundedLoansQueryHandler : IRequestHandler<GetFundedLoansQuery, BaseResponse<FundedLoanSummaryDto>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;

        public GetFundedLoansQueryHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
        }

        public async Task<BaseResponse<FundedLoanSummaryDto>> Handle(GetFundedLoansQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var loans = await _unitOfWork.LoanRequestRepository
                    .GetForLender(_userContext.UserId)
                    .Include(l => l.User)
                    .ToListAsync(cancellationToken);

                var summary = new FundedLoanSummaryDto
                {
                    FundedLoans = loans.Select(l => l.ToFundedDto(LoanMappings.FullName(l.User))).ToArray(),
                    TotalDisbursed = loans.Sum(l => l.Amount),
                    OutstandingToCollect = loans.Where(l => l.Status.IsOutstanding()).Sum(l => l.OutstandingAmount),
                    TotalCollected = loans.Sum(l => l.AmountRepaid),
                    ActiveCount = loans.Count(l => l.Status.IsOutstanding()),
                };

                return new BaseResponse<FundedLoanSummaryDto>
                {
                    success = true,
                    message = "Funded loans retrieved successfully",
                    data = summary
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetFundedLoansQueryHandler: {@error}", ex.Message);

                return new BaseResponse<FundedLoanSummaryDto>
                {
                    success = false,
                    message = "An error occurred while retrieving your funded loans"
                };
            }
        }
    }
}
