using Domain.Dtos;
using Domain.Persistence.Entities;

namespace Application.Common.Mapping
{
    /// <summary>Wallet, ledger and bank rows as the client reads them.</summary>
    public static class WalletMappings
    {
        public static WalletDto ToDto(this Wallet wallet) => new()
        {
            Id = wallet.Id,
            WalletIdentifier = wallet.WalletIdentifier,
            Balance = wallet.Balance,
            Currency = wallet.WalletAccount?.currency ?? "NGN",
            BankName = wallet.WalletAccount?.bankName,
            BankAccountName = wallet.WalletAccount?.bankAccountName,
            BankAccountNumber = wallet.WalletAccount?.bankAccountNumber,
            CreatedAt = wallet.CreatedAt,
        };

        /// <summary>
        /// A ledger row from the point of view of one user, so the client can render a signed
        /// statement without working out which side of it they were on.
        /// </summary>
        public static WalletTransactionDto ToDto(this WalletTransaction transaction, string viewerUserId)
        {
            var isCredit = transaction.ToUserId == viewerUserId;

            return new WalletTransactionDto
            {
                Id = transaction.Id,
                Amount = transaction.TransactAmount,
                Type = transaction.Type,
                Direction = isCredit ? "Credit" : "Debit",
                Reference = transaction.Reference,
                Narration = transaction.Narration,
                CounterpartyName = isCredit
                    ? LoanMappings.FullName(transaction.FromUser)
                    : LoanMappings.FullName(transaction.ToUser),
                LoanRequestId = transaction.LoanRequestId,
                CreatedAt = transaction.CreatedAt,
            };
        }

        public static BankDto ToDto(this Bank bank) => new()
        {
            Id = bank.Id,
            BankCode = bank.BankCode,
            BankName = bank.BankName,
            AccountNumber = bank.AccountNumber,
            CreatedAt = bank.CreatedAt,
        };
    }
}
