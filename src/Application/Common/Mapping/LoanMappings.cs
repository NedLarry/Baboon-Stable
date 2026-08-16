using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;

namespace Application.Common.Mapping
{
    /// <summary>
    /// One place that turns loan and ledger rows into the shapes the client reads. Seven
    /// handlers return loans; without this they would each decide separately what a loan
    /// looks like on the wire, and drift.
    /// </summary>
    public static class LoanMappings
    {
        public static decimal ProposedInterest(decimal amount, decimal amountToPayBack) =>
            amount <= 0m ? 0m : decimal.Round((amountToPayBack - amount) / amount * 100m, 2);

        public static LoanRequestDto ToMarketDto(this LoanRequest loan, string borrowerName) => new()
        {
            Id = loan.Id,
            BorrowerName = borrowerName,
            Amount = loan.Amount,
            AmountToPayBack = loan.AmountToPayBack,
            ProposedInterest = ProposedInterest(loan.Amount, loan.AmountToPayBack),
            PaybackDate = loan.PaybackDate,
            LoanPurpose = loan.LoanPurpose,
            LoanType = loan.LoanType,
            Status = loan.Status,
            CreatedAt = loan.CreatedAt,
        };

        public static LoanDetailsDto ToDetailsDto(this LoanRequest loan, string borrowerName) => new()
        {
            Id = loan.Id,
            BorrowerName = borrowerName,
            Amount = loan.Amount,
            AmountToPayBack = loan.AmountToPayBack,
            AmountRepaid = loan.AmountRepaid,
            OutstandingAmount = loan.OutstandingAmount,
            ProposedInterest = ProposedInterest(loan.Amount, loan.AmountToPayBack),
            PaybackDate = loan.PaybackDate,
            LoanPurpose = loan.LoanPurpose,
            LoanType = loan.LoanType,
            Status = loan.Status,
            ApprovedBy = loan.ApprovedBy,
            DisbursedAt = loan.DisbursedAt,
            RepaidAt = loan.RepaidAt,
            IsDue = loan.IsDue(),
            CreatedAt = loan.CreatedAt,
        };

        public static FundedLoanDto ToFundedDto(this LoanRequest loan, string borrowerName) => new()
        {
            LoanId = loan.Id,
            BorrowerName = borrowerName,
            Amount = loan.Amount,
            AmountToPayBack = loan.AmountToPayBack,
            AmountRepaid = loan.AmountRepaid,
            OutstandingAmount = loan.OutstandingAmount,
            PaybackDate = loan.PaybackDate,
            Status = loan.Status,
            DisbursedAt = loan.DisbursedAt,
        };

        /// <summary>
        /// Outstanding and on or past its payback date. The client used to make this call in the
        /// browser against whatever was in session storage.
        /// </summary>
        public static bool IsDue(this LoanRequest loan) =>
            loan.Status.IsOutstanding() && loan.PaybackDate.Date <= DateTime.UtcNow.Date;

        public static string FullName(ApplicationUser? user) =>
            user is null ? "Unknown" : $"{user.FirstName} {user.LastName}".Trim();
    }
}
