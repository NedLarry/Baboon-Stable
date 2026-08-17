using Application.Common.Behavior;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Admin.Queries
{
    /// <summary>
    /// The compliance read over the audit trail. Admin only.
    /// </summary>
    /// <remarks>
    /// Itself audited, and deliberately so: who went looking through the audit log is exactly
    /// the sort of thing an audit log is for.
    /// </remarks>
    public class GetAuditTrailQuery : IRequest<BaseResponse<AuditTrailPageDto>>, IAuditableRequest
    {
        public DateTime? From { get; set; }

        public DateTime? To { get; set; }

        public string? UserId { get; set; }

        public string? Action { get; set; }

        public AuditOutcome? Outcome { get; set; }

        /// <summary>Set to return only refusals and failures.</summary>
        public bool FailuresOnly { get; set; }

        public int Page { get; set; } = 1;

        public int PageSize { get; set; } = 50;

        public string AuditAction => "Admin.ReadAuditTrail";
    }

    public class GetAuditTrailQueryHandler : IRequestHandler<GetAuditTrailQuery, BaseResponse<AuditTrailPageDto>>
    {
        private const int MaxPageSize = 200;

        private readonly IUnitOfworkRepository _unitOfWork;

        public GetAuditTrailQueryHandler(IUnitOfworkRepository unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<BaseResponse<AuditTrailPageDto>> Handle(GetAuditTrailQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var repository = _unitOfWork.AuditTrailRepository;

                var query = request.FailuresOnly
                    ? repository.GetFailures(request.From)
                    : repository.Search(request.From, request.To, request.UserId, request.Action, request.Outcome);

                var page = Math.Max(1, request.Page);
                var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

                var total = await query.CountAsync(cancellationToken);

                var entries = await query
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(a => new AuditTrailEntryDto
                    {
                        Id = a.Id,
                        Action = a.Action,
                        Outcome = a.Outcome,
                        UserId = a.UserId,
                        UserEmail = a.UserEmail,
                        UserRoles = a.UserRoles,
                        IpAddress = a.IpAddress,
                        UserAgent = a.UserAgent,
                        HttpMethod = a.HttpMethod,
                        Path = a.Path,
                        CorrelationId = a.CorrelationId,
                        EntityType = a.EntityType,
                        EntityId = a.EntityId,
                        Amount = a.Amount,
                        Reference = a.Reference,
                        StatusMessage = a.StatusMessage,
                        RequestSnapshot = a.RequestSnapshot,
                        DurationMs = a.DurationMs,
                        OccurredAt = a.CreatedAt,
                    })
                    .ToArrayAsync(cancellationToken);

                return new BaseResponse<AuditTrailPageDto>
                {
                    success = true,
                    message = "Audit trail retrieved successfully",
                    data = new AuditTrailPageDto
                    {
                        Entries = entries,
                        Page = page,
                        PageSize = pageSize,
                        TotalCount = total,
                        TotalPages = (int)Math.Ceiling(total / (double)pageSize),
                    }
                };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at GetAuditTrailQueryHandler: {@error}", ex.Message);

                return new BaseResponse<AuditTrailPageDto>
                {
                    success = false,
                    message = "An error occurred while retrieving the audit trail"
                };
            }
        }
    }
}
