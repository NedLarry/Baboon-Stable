using Domain.Enums;

namespace Domain.Dtos
{
    /// <summary>
    /// The signed-in user's own wallet. Carries the virtual account details alongside the
    /// balance so a borrower can see where to pay money in - previously a wallet was only
    /// readable through the Admin endpoints.
    /// </summary>
    public class WalletDto
    {
        public long Id { get; set; }

        public string WalletIdentifier { get; set; }

        public decimal Balance { get; set; }

        public string Currency { get; set; } = "NGN";

        public string? BankName { get; set; }

        public string? BankAccountName { get; set; }

        public string? BankAccountNumber { get; set; }

        public DateTime CreatedAt { get; set; }
    }

    public class WalletTransactionDto
    {
        public long Id { get; set; }

        public decimal Amount { get; set; }

        public WalletTransactionType Type { get; set; }

        /// <summary>Credit or Debit, from the perspective of the caller who asked.</summary>
        public string Direction { get; set; }

        public string? Reference { get; set; }

        public string? Narration { get; set; }

        public string? CounterpartyName { get; set; }

        public long? LoanRequestId { get; set; }

        public DateTime CreatedAt { get; set; }
    }

    /// <summary>What a repayment actually did, including the reference to quote in support.</summary>
    public class RepaymentResultDto
    {
        public long LoanId { get; set; }

        public string Reference { get; set; }

        public decimal AmountPaid { get; set; }

        public decimal AmountRepaid { get; set; }

        public decimal OutstandingAmount { get; set; }

        public decimal WalletBalance { get; set; }

        public LoanApprovalStatus Status { get; set; }

        public bool IsSettled { get; set; }
    }

    public class BankDto
    {
        public long Id { get; set; }

        public string BankCode { get; set; }

        public string? BankName { get; set; }

        public string AccountNumber { get; set; }

        public DateTime CreatedAt { get; set; }
    }
}
