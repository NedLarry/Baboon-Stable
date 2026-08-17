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
    /// The caller's own loans, filtered by what the screen asking needs. The repayment and
    /// history screens both used to do this filtering in the browser over session storage,
    /// which made the client the authority on what is owed.
    /// </summary>
    public class GetMyLoansQuery : IRequest<BaseResponse<LoanDetailsDto[]>>
    {
        public LoanScope Scope { get; set; } = LoanScope.All;
    }

    public enum LoanScope
    {
        /// <summary>Everything, newest first.</summary>
        All = 0,

        /// <summary>Outstanding and on or past the payback date - the repayment screen.</summary>
        Due = 1,

        /// <summary>Settled loans - the history screen.</summary>
        History = 2,

        /// <summary>Outstanding, due or not.</summary>
        Outstanding = 3,
    }

    public class GetMyLoansQueryHandler : IRequestHandler<GetMyLoansQuery, BaseResponse<LoanDetailsDto[]>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;

        public GetMyLoansQueryHandler(IUnitOfworkRepository unitOfWork, IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
        }

        public async Task<BaseResponse<LoanDetailsDto[]>> Handle(GetMyLoansQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var loans = await _unitOfWork.LoanRequestRepository
                    .GetForBorrower(_userContext.UserId)
                    .Include(l => l.User)
                    .ToListAsync(cancellationToken);

                // Filtered in memory rather than in SQL: IsDue and IsOutstanding are the single
                // definition of those words for the whole application, and duplicating them as
                // a translatable expression is how the two drift apart.
                var filtered = request.Scope switch
                {
                    LoanScope.Due => loans.Where(l => l.IsDue()),
                    LoanScope.History => loans.Where(l => l.Status == LoanApprovalStatus.Repaid),
                    LoanScope.Outstanding => loans.Where(l => l.Status.IsOutstanding()),
                    _ => loans,
                };

                return new BaseResponse<LoanDetailsDto[]>
                {
                    success = true,
                    message = "Loans retrieved successfully",
                    data = filtered.Select(l => l.ToDetailsDto(LoanMappings.FullName(l.User))).ToArray()
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetMyLoansQueryHandler: {@error}", ex.Message);

                return new BaseResponse<LoanDetailsDto[]>
                {
                    success = false,
                    message = "An error occurred while retrieving your loans"
                };
            }
        }
    }
}
