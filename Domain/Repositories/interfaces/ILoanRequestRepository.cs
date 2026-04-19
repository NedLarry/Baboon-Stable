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
    }
}
