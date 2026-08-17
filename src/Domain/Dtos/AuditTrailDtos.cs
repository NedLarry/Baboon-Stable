using Domain.Enums;

namespace Domain.Dtos
{
    public class AuditTrailEntryDto
    {
        public long Id { get; set; }

        public string Action { get; set; }

        public AuditOutcome Outcome { get; set; }

        public string? UserId { get; set; }

        public string? UserEmail { get; set; }

        public string? UserRoles { get; set; }

        public string? IpAddress { get; set; }

        public string? UserAgent { get; set; }

        public string? HttpMethod { get; set; }

        public string? Path { get; set; }

        public string? CorrelationId { get; set; }

        public string? EntityType { get; set; }

        public string? EntityId { get; set; }

        public decimal? Amount { get; set; }

        public string? Reference { get; set; }

        public string? StatusMessage { get; set; }

        /// <summary>Redacted request body. Never contains a PIN, password or token.</summary>
        public string? RequestSnapshot { get; set; }

        public int DurationMs { get; set; }

        /// <summary>Named for what it means, rather than exposing the base entity's CreatedAt.</summary>
        public DateTime OccurredAt { get; set; }
    }

    public class AuditTrailPageDto
    {
        public AuditTrailEntryDto[] Entries { get; set; } = Array.Empty<AuditTrailEntryDto>();

        public int Page { get; set; }

        public int PageSize { get; set; }

        public int TotalCount { get; set; }

        public int TotalPages { get; set; }
    }
}
