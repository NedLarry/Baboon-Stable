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
    public class EmailVerificationRepository : Repository<EmailVerification>, IEmailVerificationRepository
    {
        private readonly ApplicationDbContext _context;

        public EmailVerificationRepository(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }
    }
}
