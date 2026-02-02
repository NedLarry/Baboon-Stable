namespace Domain.Persistence.Entities
{
    public class LoanRequest : Domain.Persistence.Base.Base
    {
        public decimal Amount { get; set; }

        public long DurationInMonths { get; set; }

        public long NumberOnInstallments { get; set; }
    }
}
