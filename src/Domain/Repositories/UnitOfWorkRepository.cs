using Domain.Persistence;
using Domain.Repositories.interfaces;

namespace Domain.Repositories
{
    public class UnitOfWorkRepository : IUnitOfworkRepository
    {
        private readonly ApplicationDbContext _context;

        public UnitOfWorkRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public ILoanRequestRepository LoanRequestRepository => new LoanRequestRepository(_context);

        public IEmailVerificationRepository EmailVerificationRepository => new EmailVerificationRepository(_context);

        public IWalletRepository WalletRepository => new WalletRepository(_context);

        public IWalletTransactionRepository WalletTransactionRepository => new WalletTransactionRepository(_context);

        public IWalletAccountRepository WalletAccountRepository => new WalletAccountRepository(_context);

        public IBankRepository BankRepository => new BankRepository(_context);

        public ITransactionPinRepository TransactionPinRepository => new TransactionPinRepository(_context);

        public IAuditTrailRepository AuditTrailRepository => new AuditTrailRepository(_context);

        public async Task<bool> CommitAsync()
        {
            var result = await _context.SaveChangesAsync();
            return result > 0;
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default)
        {
            // A caller already inside a transaction (the seeder, for one) must not open a second
            // one - nesting is not supported and would throw before the work ever ran.
            if (_context.Database.CurrentTransaction is not null)
            {
                return await operation();
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                var result = await operation();

                await transaction.CommitAsync(cancellationToken);

                return result;
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }
    }
}
