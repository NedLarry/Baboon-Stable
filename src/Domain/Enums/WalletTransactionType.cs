namespace Domain.Enums
{
    /// <summary>
    /// What moved the money. Until now every <see cref="Persistence.Entities.WalletTransaction"/>
    /// looked alike, so a repayment could not be told apart from a disbursement when building a
    /// statement.
    /// </summary>
    public enum WalletTransactionType
    {
        /// <summary>Money paid into a wallet from outside the platform.</summary>
        Funding = 0,

        /// <summary>A lender's money moving to a borrower against a loan.</summary>
        Disbursement = 1,

        /// <summary>A borrower paying a lender back.</summary>
        Repayment = 2,

        /// <summary>Money leaving a wallet for a bank account.</summary>
        Withdrawal = 3,
    }
}
