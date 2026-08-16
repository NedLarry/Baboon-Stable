using Domain.Dtos;
using Domain.Persistence.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Repositories.interfaces
{
    public interface ILoanRequestRepository : IRepository<LoanRequest>
    {
        IQueryable<LoanRequestDto> GetAllInitiatedRequests();

        /// <summary>Loans this user took out, newest first.</summary>
        IQueryable<LoanRequest> GetForBorrower(string userId);

        /// <summary>Loans this user funded, newest first.</summary>
        IQueryable<LoanRequest> GetForLender(string lenderUserId);
    }
}
