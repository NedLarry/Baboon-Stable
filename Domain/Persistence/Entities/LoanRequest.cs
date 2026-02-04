using Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Domain.Persistence.Entities
{
    public class  LoanRequest :  Base.Base
    {
        [Precision(18, 2)]
        public decimal Amount { get; set; }

        public long DurationInMonths { get; set; }

        public long NumberOnInstallments { get; set; }

        public string? ApprovedBy { get; set; }

        public LoanApprovalStatus Status { get; set; }
    }
}
