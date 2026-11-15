using Application.Common.Loans;
using Domain.Persistence.Entities;

namespace Application.Emails
{
    /// <summary>
    /// Everything the three loan notices render, assembled once by the caller.
    /// </summary>
    /// <remarks>
    /// A model rather than a long parameter list: all three templates want the same loan figures
    /// and the same "how to pay" block, and the wallet details are the whole point of that block -
    /// a chasing email with no account number to pay into is just an accusation.
    /// </remarks>
    public class LoanNoticeModel
    {
        public required LoanRequest Loan { get; init; }

        /// <summary>The borrower's virtual account, so the email can say where to send money.</summary>
        public Wallet? Wallet { get; init; }

        public required LoanScheduleOptions Options { get; init; }

        /// <summary>Which reminder this is; ignored by the overdue notices.</summary>
        public DueReminderTier Tier { get; init; }

        public int DaysOverdue { get; init; }

        public string BankName => Wallet?.WalletAccount?.bankName ?? "your eLoans wallet";

        public string AccountNumber => Wallet?.WalletAccount?.bankAccountNumber ?? Wallet?.WalletIdentifier ?? "-";

        public string AccountName => Wallet?.WalletAccount?.bankAccountName ?? "-";
    }
}
