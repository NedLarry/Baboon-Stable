using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Repositories
{
    public class WalletRepository : Repository<Wallet>, IWalletRepository
    {
        private readonly ApplicationDbContext _context;
        public WalletRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }
    }
}
