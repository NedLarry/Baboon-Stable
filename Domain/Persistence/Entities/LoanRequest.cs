using Microsoft.EntityFrameworkCore;

namespace Domain.Persistence.Entities
{
    public class LoanRequest : Domain.Persistence.Base.Base
    {
        [Precision(18, 2)]
        public decimal Amount { get; set; }

        public long DurationInMonths { get; set; }

        public long NumberOnInstallments { get; set; }
    }
}
