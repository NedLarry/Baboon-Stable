using Domain.Enums;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.EntityFrameworkCore;

namespace Domain.Repositories
{
    public class AuditTrailRepository : Repository<AuditTrail>, IAuditTrailRepository
    {
        private readonly ApplicationDbContext _context;

        public AuditTrailRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }

        public async Task WriteAsync(AuditTrail entry, CancellationToken cancellationToken = default)
        {
            await _context.AuditTrails.AddAsync(entry, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
        }

        public IQueryable<AuditTrail> GetForUser(string userId) =>
            Newest(_context.AuditTrails.Where(a => a.UserId == userId));

        public IQueryable<AuditTrail> GetForAction(string action) =>
            Newest(_context.AuditTrails.Where(a => a.Action == action));

        public IQueryable<AuditTrail> GetForEntity(string entityType, string entityId) =>
            Newest(_context.AuditTrails.Where(a => a.EntityType == entityType && a.EntityId == entityId));

        public IQueryable<AuditTrail> Search(
            DateTime? from = null,
            DateTime? to = null,
            string? userId = null,
            string? action = null,
            AuditOutcome? outcome = null)
        {
            var query = _context.AuditTrails.AsQueryable();

            if (from is not null) query = query.Where(a => a.CreatedAt >= from);
            if (to is not null) query = query.Where(a => a.CreatedAt <= to);
            if (!string.IsNullOrWhiteSpace(userId)) query = query.Where(a => a.UserId == userId);
            if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
            if (outcome is not null) query = query.Where(a => a.Outcome == outcome);

            return Newest(query);
        }

        public IQueryable<AuditTrail> GetFailures(DateTime? since = null)
        {
            var query = _context.AuditTrails.Where(a => a.Outcome != AuditOutcome.Success);

            if (since is not null)
            {
                query = query.Where(a => a.CreatedAt >= since);
            }

            return Newest(query);
        }

        public async Task<int> CountAsync(DateTime? from = null, DateTime? to = null)
        {
            var query = _context.AuditTrails.AsQueryable();

            if (from is not null) query = query.Where(a => a.CreatedAt >= from);
            if (to is not null) query = query.Where(a => a.CreatedAt <= to);

            return await query.CountAsync();
        }

        private static IQueryable<AuditTrail> Newest(IQueryable<AuditTrail> query) =>
            query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id);

        // The trail is append-only. Leaving the inherited mutators callable would make the
        // evidence editable by the code most likely to want it gone.
        public new Task UpdateAsync(AuditTrail entity) => throw Immutable(nameof(UpdateAsync));

        public new Task UpdateRangeAsync(IEnumerable<AuditTrail> entities) => throw Immutable(nameof(UpdateRangeAsync));

        public new Task DeleteAsync(object id) => throw Immutable(nameof(DeleteAsync));

        public new Task RemoveRangeAsync(IEnumerable<AuditTrail> entities) => throw Immutable(nameof(RemoveRangeAsync));

        private static InvalidOperationException Immutable(string member) =>
            new($"AuditTrail is append-only; {member} is not supported. " +
                "Retention is a database-level concern, not an application one.");
    }
}
