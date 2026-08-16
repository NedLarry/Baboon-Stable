using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Admin.Queries
{
    public class GetLoansQuery : IRequest<BaseResponse<IReadOnlyList<AdminLoanDto>>>
    {
        /// <summary>Optional filter; all loans are returned when omitted.</summary>
        public LoanApprovalStatus? Status { get; set; }
    }

    public class GetLoansQueryHandler : IRequestHandler<GetLoansQuery, BaseResponse<IReadOnlyList<AdminLoanDto>>>
    {
        private readonly ApplicationDbContext _context;

        public GetLoansQueryHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<BaseResponse<IReadOnlyList<AdminLoanDto>>> Handle(GetLoansQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var query = _context.LoanRequests.AsNoTracking();

                if (request.Status.HasValue)
                {
                    query = query.Where(l => l.Status == request.Status.Value);
                }

                var loans = await query
                    .OrderByDescending(l => l.CreatedAt)
                    .Select(l => new AdminLoanDto
                    {
                        Id = l.Id,
                        Amount = l.Amount,
                        PaybackDate = l.PaybackDate,
                        Status = l.Status,
                        ApprovedBy = l.ApprovedBy,
                        UserId = l.UserId,
                        UserEmail = l.User.Email,
                        UserFullName = l.User.FirstName + " " + l.User.LastName,
                        CreatedAt = l.CreatedAt,
                    })
                    .ToListAsync(cancellationToken);

                return new BaseResponse<IReadOnlyList<AdminLoanDto>>
                {
                    success = true,
                    message = "Loans retrieved successfully.",
                    data = loans
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error retrieving loans for admin");

                return new BaseResponse<IReadOnlyList<AdminLoanDto>>
                {
                    success = false,
                    message = "An error occurred while retrieving loans."
                };
            }
        }
    }
}
