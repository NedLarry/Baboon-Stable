using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.EntityFrameworkCore;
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
                // Projects the borrower's display name, not InitiatedBy. This list is the open
                // loan market, and the email it used to carry went to every caller.
                var query = from lr in _context.LoanRequests
                            join u in _context.Users on lr.UserId equals u.Id
                            where lr.Status == LoanApprovalStatus.Initiated
                            orderby lr.CreatedAt descending
                            select new LoanRequestDto
                            {
                                Id = lr.Id,
                                BorrowerName = u.FirstName + " " + u.LastName,
                                Amount = lr.Amount,
                                AmountToPayBack = lr.AmountToPayBack,
                                // Rounded here as well as in LoanMappings, so the market list and
                                // the loan detail do not disagree in the tenth decimal place.
                                ProposedInterest = lr.Amount <= 0
                                    ? 0
                                    : Math.Round((lr.AmountToPayBack - lr.Amount) / lr.Amount * 100, 2),
                                PaybackDate = lr.PaybackDate,
                                LoanPurpose = lr.LoanPurpose,
                                LoanType = lr.LoanType,
                                Status = lr.Status,
                                CreatedAt = lr.CreatedAt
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

        public IQueryable<LoanRequest> GetForBorrower(string userId) =>
            _context.LoanRequests
                .Where(l => l.UserId == userId)
                .OrderByDescending(l => l.CreatedAt);

        public IQueryable<LoanRequest> GetForLender(string lenderUserId) =>
            _context.LoanRequests
                .Where(l => l.ApprovedByUserId == lenderUserId)
                .OrderByDescending(l => l.CreatedAt);
    }
}
