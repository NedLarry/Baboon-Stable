using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using System.Linq.Expressions;

namespace StrategicBaboon.UnitTests.Fakes;

/// <summary>
/// In-memory stand-ins for the repositories the PIN and audit services touch.
/// </summary>
/// <remarks>
/// Hand-written rather than mocked. These services read a record, mutate it and save it back, so
/// what the tests need is a store that behaves like EF's change tracker - handing back the same
/// instance each time - not a call recorder. Members nothing under test uses throw rather than
/// returning a silent default, so a future test cannot pass against an empty stub by accident.
/// </remarks>
public class InMemoryRepository<TEntity> : IRepository<TEntity> where TEntity : class
{
    protected readonly List<TEntity> Items = new();

    public IReadOnlyList<TEntity> All => Items;

    public Task InsertAsync(TEntity entity)
    {
        Items.Add(entity);
        return Task.CompletedTask;
    }

    public void Insert(TEntity entity) => Items.Add(entity);

    // The instance is already in the list; EF-style tracking means there is nothing to copy back.
    public Task UpdateAsync(TEntity entity) => Task.CompletedTask;

    public Task<TEntity> GetSingleAsync(Expression<Func<TEntity, bool>> predicate) =>
        Task.FromResult(Items.AsQueryable().FirstOrDefault(predicate)!);

    public Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate) =>
        Task.FromResult(Items.AsQueryable().Any(predicate));

    public Task<int> CountAsync(Expression<Func<TEntity, bool>> predicate) =>
        Task.FromResult(Items.AsQueryable().Count(predicate));

    public IQueryable<TEntity> GetAllQuery() => Items.AsQueryable();

    public IQueryable<TEntity> GetQuery() => Items.AsQueryable();

    public Task<IEnumerable<TEntity>> GetAllAsync() => Task.FromResult<IEnumerable<TEntity>>(Items);

    public Task<IEnumerable<TEntity>> GetAsync(Func<TEntity, bool> predicate) =>
        Task.FromResult(Items.Where(predicate));

    public Task<IQueryable<TEntity>> GetQueryAsync(Func<TEntity, bool> predicate) =>
        Task.FromResult(Items.Where(predicate).AsQueryable());

    public Task InsertRangeAsync(IEnumerable<TEntity> entities)
    {
        Items.AddRange(entities);
        return Task.CompletedTask;
    }

    public Task UpdateRangeAsync(IEnumerable<TEntity> entities) => Task.CompletedTask;

    public Task RemoveRangeAsync(IEnumerable<TEntity> entities)
    {
        foreach (var entity in entities) Items.Remove(entity);
        return Task.CompletedTask;
    }

    public Task<TEntity> GetByIdAsync(object id) => throw NotUsed(nameof(GetByIdAsync));

    public Task DeleteAsync(object id) => throw NotUsed(nameof(DeleteAsync));

    private static NotSupportedException NotUsed(string member) =>
        new($"{typeof(TEntity).Name}.{member} is not implemented by the in-memory fake. " +
            "Add it here if a test now needs it, rather than relying on a default.");
}

public class FakeTransactionPinRepository : InMemoryRepository<TransactionPin>, ITransactionPinRepository
{
    public Task<TransactionPin?> GetForUserAsync(string userId) =>
        Task.FromResult(Items.FirstOrDefault(p => p.UserId == userId));

    public Task<bool> ExistsForUserAsync(string userId) =>
        Task.FromResult(Items.Any(p => p.UserId == userId));
}

public class FakeAuditTrailRepository : InMemoryRepository<AuditTrail>, IAuditTrailRepository
{
    /// <summary>Set to make the audit write blow up, so the caller's resilience can be checked.</summary>
    public Exception? ThrowOnWrite { get; set; }

    public Task WriteAsync(AuditTrail entry, CancellationToken cancellationToken = default)
    {
        if (ThrowOnWrite is not null)
        {
            throw ThrowOnWrite;
        }

        Items.Add(entry);
        return Task.CompletedTask;
    }

    public IQueryable<AuditTrail> GetForUser(string userId) =>
        Items.Where(a => a.UserId == userId).AsQueryable();

    public IQueryable<AuditTrail> GetForAction(string action) =>
        Items.Where(a => a.Action == action).AsQueryable();

    public IQueryable<AuditTrail> GetForEntity(string entityType, string entityId) =>
        Items.Where(a => a.EntityType == entityType && a.EntityId == entityId).AsQueryable();

    public IQueryable<AuditTrail> Search(
        DateTime? from = null,
        DateTime? to = null,
        string? userId = null,
        string? action = null,
        AuditOutcome? outcome = null)
    {
        var query = Items.AsQueryable();

        if (from is not null) query = query.Where(a => a.CreatedAt >= from);
        if (to is not null) query = query.Where(a => a.CreatedAt <= to);
        if (!string.IsNullOrWhiteSpace(userId)) query = query.Where(a => a.UserId == userId);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
        if (outcome is not null) query = query.Where(a => a.Outcome == outcome);

        return query;
    }

    public IQueryable<AuditTrail> GetFailures(DateTime? since = null)
    {
        var query = Items.Where(a => a.Outcome != AuditOutcome.Success);

        if (since is not null) query = query.Where(a => a.CreatedAt >= since);

        return query.AsQueryable();
    }

    public Task<int> CountAsync(DateTime? from = null, DateTime? to = null)
    {
        var query = Items.AsQueryable();

        if (from is not null) query = query.Where(a => a.CreatedAt >= from);
        if (to is not null) query = query.Where(a => a.CreatedAt <= to);

        return Task.FromResult(query.Count());
    }
}

public class FakeUnitOfWork : IUnitOfworkRepository
{
    public FakeTransactionPinRepository Pins { get; } = new();

    public FakeAuditTrailRepository Audits { get; } = new();

    public int CommitCount { get; private set; }

    public ITransactionPinRepository TransactionPinRepository => Pins;

    public IAuditTrailRepository AuditTrailRepository => Audits;

    public Task<bool> CommitAsync()
    {
        CommitCount++;
        return Task.FromResult(true);
    }

    public Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default) =>
        operation();

    // Not reached by anything these tests exercise.
    public ILoanRequestRepository LoanRequestRepository => throw NotUsed(nameof(LoanRequestRepository));

    public IEmailVerificationRepository EmailVerificationRepository => throw NotUsed(nameof(EmailVerificationRepository));

    public IWalletRepository WalletRepository => throw NotUsed(nameof(WalletRepository));

    public IWalletTransactionRepository WalletTransactionRepository => throw NotUsed(nameof(WalletTransactionRepository));

    public IWalletAccountRepository WalletAccountRepository => throw NotUsed(nameof(WalletAccountRepository));

    public IBankRepository BankRepository => throw NotUsed(nameof(BankRepository));

    private static NotSupportedException NotUsed(string member) =>
        new($"FakeUnitOfWork.{member} is not wired up. Add it if a test now needs it.");
}
