using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.EntityFrameworkCore;

namespace Domain.Repositories
{
    public class TransactionPinRepository : Repository<TransactionPin>, ITransactionPinRepository
    {
        private readonly ApplicationDbContext _context;

        public TransactionPinRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }

        public async Task<TransactionPin?> GetForUserAsync(string userId) =>
            await _context.TransactionPins.FirstOrDefaultAsync(p => p.UserId == userId);

        public async Task<bool> ExistsForUserAsync(string userId) =>
            await _context.TransactionPins.AnyAsync(p => p.UserId == userId);
    }

}
