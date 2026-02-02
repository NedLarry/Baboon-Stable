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

        public async Task<bool> CommitAsync()
        {
            var result = await _context.SaveChangesAsync();
            return result > 0;
        }
    }
}
