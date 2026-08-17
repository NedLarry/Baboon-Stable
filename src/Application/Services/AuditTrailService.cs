using Application.Common.Behavior;
using Application.Services.interfaces;
using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Serilog;
using System.Text.Json;

namespace Application.Services
{
    public interface IAuditTrailService
    {
        /// <summary>Records an attempt at an auditable action.</summary>
        Task RecordAsync(
            IAuditableRequest descriptor,
            AuditOutcome outcome,
            string? statusMessage,
            object payload,
            int durationMs,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Records something that did not come through the MediatR pipeline - a login, a
        /// verification link being followed.
        /// </summary>
        Task RecordAsync(
            string action,
            AuditOutcome outcome,
            string? statusMessage,
            string? entityType = null,
            string? entityId = null,
            decimal? amount = null,
            string? reference = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Writes the audit trail.
    /// </summary>
    /// <remarks>
    /// Never throws into the caller. An audit write that fails must not roll back or block the
    /// business operation - the correct behaviour is a loud log line and a completed transaction,
    /// not a refused loan because a logging table was full.
    /// </remarks>
    public class AuditTrailService : IAuditTrailService
    {
        /// <summary>
        /// Substrings that mark a property as secret-bearing. Matched anywhere in the name, not
        /// against a list of exact names.
        /// </summary>
        /// <remarks>
        /// An exact-name list was the first attempt and it leaked: it covered <c>Pin</c>,
        /// <c>CurrentPin</c> and <c>NewPin</c> but not <c>ConfirmPin</c>, so a set-PIN request
        /// wrote the PIN into the audit table in clear text. Substring matching fails the safe
        /// way round - a false positive costs one redacted field in a log, a false negative
        /// puts a live credential in the table most likely to be exported.
        /// </remarks>
        private static readonly string[] SecretMarkers =
        {
            "pin", "password", "token", "secret", "credential", "otp",
        };

        /// <summary>
        /// Exact names redacted on top of the markers. Kept separate because these are short
        /// enough that matching them as substrings would catch unrelated properties.
        /// </summary>
        private static readonly HashSet<string> RedactedExact = new(StringComparer.OrdinalIgnoreCase)
        {
            "BVN", "NIN",
        };

        /// <summary>
        /// Whether a property of that name is treated as secret-bearing and redacted. Public so
        /// the test suite can sweep every auditable command and assert none slips through.
        /// </summary>
        public static bool IsSecret(string propertyName) =>
            RedactedExact.Contains(propertyName) ||
            SecretMarkers.Any(marker => propertyName.Contains(marker, StringComparison.OrdinalIgnoreCase));

        private static readonly JsonSerializerOptions SnapshotOptions = new() { WriteIndented = false };

        /// <summary>Postgres text is unbounded, but an audit row is evidence, not a payload dump.</summary>
        private const int MaxSnapshotLength = 4000;

        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IUserContext _userContext;
        private readonly IRequestContext _requestContext;

        public AuditTrailService(
            IUnitOfworkRepository unitOfWork,
            IUserContext userContext,
            IRequestContext requestContext)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
            _requestContext = requestContext;
        }

        public Task RecordAsync(
            IAuditableRequest descriptor,
            AuditOutcome outcome,
            string? statusMessage,
            object payload,
            int durationMs,
            CancellationToken cancellationToken = default) =>
            WriteAsync(new AuditTrail
            {
                Action = descriptor.AuditAction,
                Outcome = outcome,
                EntityType = descriptor.AuditEntityType,
                EntityId = descriptor.AuditEntityId,
                Amount = descriptor.AuditAmount,
                Reference = (descriptor as AuditDescriptor)?.AuditReference,
                StatusMessage = Truncate(statusMessage, 1000),
                RequestSnapshot = Snapshot(payload),
                DurationMs = durationMs,
            }, cancellationToken);

        public Task RecordAsync(
            string action,
            AuditOutcome outcome,
            string? statusMessage,
            string? entityType = null,
            string? entityId = null,
            decimal? amount = null,
            string? reference = null,
            CancellationToken cancellationToken = default) =>
            WriteAsync(new AuditTrail
            {
                Action = action,
                Outcome = outcome,
                EntityType = entityType,
                EntityId = entityId,
                Amount = amount,
                Reference = reference,
                StatusMessage = Truncate(statusMessage, 1000),
            }, cancellationToken);

        private async Task WriteAsync(AuditTrail entry, CancellationToken cancellationToken)
        {
            try
            {
                entry.UserId = _userContext.UserId;
                entry.UserEmail = _userContext.Email;
                entry.UserRoles = _requestContext.Roles;
                entry.IpAddress = _requestContext.IpAddress;
                entry.UserAgent = Truncate(_requestContext.UserAgent, 512);
                entry.HttpMethod = _requestContext.HttpMethod;
                entry.Path = Truncate(_requestContext.Path, 512);
                entry.CorrelationId = _requestContext.CorrelationId;
                entry.CreatedAt = DateTime.UtcNow;
                entry.ModifiedAt = entry.CreatedAt;
                entry.InitiatedBy = _userContext.Email;

                await _unitOfWork.AuditTrailRepository.WriteAsync(entry, cancellationToken);
            }
            catch (Exception ex)
            {
                // Loud, because a gap in the trail is itself a compliance problem - but not
                // thrown, because failing the user's transaction over it would be worse.
                Log.Error(ex, "AUDIT WRITE FAILED for {Action} by {User}. The action itself was not affected.",
                    entry.Action, entry.UserEmail ?? "anonymous");
            }
        }

        /// <summary>Serialises the request with every secret-bearing property replaced.</summary>
        private static string? Snapshot(object payload)
        {
            try
            {
                var scrubbed = payload.GetType()
                    .GetProperties()
                    .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                    .ToDictionary(
                        p => p.Name,
                        p => IsSecret(p.Name) ? "[redacted]" : SafeValue(p.GetValue(payload)));

                return Truncate(JsonSerializer.Serialize(scrubbed, SnapshotOptions), MaxSnapshotLength);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not snapshot the request for audit");

                return null;
            }
        }

        private static object? SafeValue(object? value) => value switch
        {
            null => null,
            string or bool or decimal or int or long or double or DateTime or Enum => value,
            // Anything richer is summarised rather than walked - a snapshot should not drag an
            // entity graph and its navigation properties into the audit table.
            _ => value.ToString(),
        };

        private static string? Truncate(string? value, int max) =>
            value is null || value.Length <= max ? value : value[..max];
    }
}
