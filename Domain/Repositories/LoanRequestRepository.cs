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
    public class LoanRequestRepository : Repository<LoanRequest>, ILoanRequestRepository
    {
        private readonly ApplicationDbContext _context;

        public LoanRequestRepository(ApplicationDbContext context) :base(context)
        {
            _context = context;   
        }
    }
}
