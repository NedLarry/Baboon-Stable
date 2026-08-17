using Domain.Enums;
using Domain.Persistence.Entities;

namespace Domain.Repositories.interfaces
{
    /// <summary>
    /// Reads and appends the audit trail.
    /// </summary>
    /// <remarks>
    /// There is deliberately no update or delete here. An audit row is evidence; the point of it
    /// is that it cannot be tidied up afterwards by whoever it incriminates. The generic
    /// <see cref="IRepository{TEntity}"/> members that would allow it are overridden to throw.
    /// </remarks>
    public interface IAuditTrailRepository : IRepository<AuditTrail>
    {
        /// <summary>
        /// Appends an entry and saves it immediately.
        /// </summary>
        /// <remarks>
        /// Committed outside whatever transaction the business operation is running in. A
        /// refused or rolled-back action still has to leave a trace - sharing the transaction
        /// would roll every failed attempt's own evidence back with it.
        /// </remarks>
        Task WriteAsync(AuditTrail entry, CancellationToken cancellationToken = default);

        /// <summary>Everything one user did, newest first.</summary>
        IQueryable<AuditTrail> GetForUser(string userId);

        /// <summary>Every occurrence of one action, e.g. <c>Loan.Repay</c>.</summary>
        IQueryable<AuditTrail> GetForAction(string action);

        /// <summary>Everything touching one entity - the history of a single loan or wallet.</summary>
        IQueryable<AuditTrail> GetForEntity(string entityType, string entityId);

        /// <summary>
        /// The compliance query: anything in a window, narrowed by whichever filters are given.
        /// </summary>
        IQueryable<AuditTrail> Search(
            DateTime? from = null,
            DateTime? to = null,
            string? userId = null,
            string? action = null,
            AuditOutcome? outcome = null);

        /// <summary>
        /// Refusals and failures only, newest first. What an investigation starts from.
        /// </summary>
        IQueryable<AuditTrail> GetFailures(DateTime? since = null);

        Task<int> CountAsync(DateTime? from = null, DateTime? to = null);
    }
}
