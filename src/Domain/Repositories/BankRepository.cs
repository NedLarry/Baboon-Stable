using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;

namespace Domain.Repositories
{
    public class BankRepository : Repository<Bank>, IBankRepository
    {
        private readonly ApplicationDbContext _context;

        public BankRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }
    }
}
