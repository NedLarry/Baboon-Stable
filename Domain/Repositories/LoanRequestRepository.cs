using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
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

        public IQueryable<LoanRequestDto> GetAllInitiatedRequests()
        {
            try
            {
                var query = from lr in _context.LoanRequests where lr.Status.Equals(LoanApprovalStatus.Initiated) && lr.PaybackDate != null
                            select new LoanRequestDto
                            {
                                Id = lr.Id,
                                InitiatedBy = lr.InitiatedBy,
                                Amount = lr.Amount,
                                PaybackDate = lr.PaybackDate
                            };
                Log.Information("Loan intiaited loan requests fetched successfully.");
                return query;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "An error occurred while fetching initiated loan requests.: {@err}", ex.Message);
                return null;
            }
        }
    }
}
