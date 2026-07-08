using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;

namespace Domain.Repositories
{
    public class WalletAccountRepository : Repository<WalletAccount>, IWalletAccountRepository
    {
        private readonly ApplicationDbContext _context;
        public WalletAccountRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }
    }
}
