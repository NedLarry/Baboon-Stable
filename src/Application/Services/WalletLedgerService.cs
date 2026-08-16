using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Serilog;

namespace Application.Services
{
    public interface IWalletLedgerService
    {
        /// <summary>
        /// Moves money between two wallets and records it. Adjusts balances and stages the
        /// ledger row but does not commit - the caller owns the transaction, because a transfer
        /// is only ever correct alongside whatever else it is part of (a loan status change,
        /// a repayment total).
        /// </summary>
        Task<WalletTransaction> TransferAsync(
            Wallet from,
            Wallet to,
            decimal amount,
            WalletTransactionType type,
            string reference,
            string? narration = null,
            long? loanRequestId = null);

        /// <summary>
        /// Credits a wallet from outside the platform - a bank payment landing on the virtual
        /// account. There is no counterparty wallet, so the ledger records the holder on both
        /// sides and the type tells the two apart.
        /// </summary>
        Task<WalletTransaction> CreditAsync(
            Wallet wallet,
            decimal amount,
            WalletTransactionType type,
            string reference,
            string? narration = null);
    }

    public class WalletLedgerService : IWalletLedgerService
    {
        private readonly IUnitOfworkRepository _unitOfWork;

        public WalletLedgerService(IUnitOfworkRepository unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<WalletTransaction> TransferAsync(
            Wallet from,
            Wallet to,
            decimal amount,
            WalletTransactionType type,
            string reference,
            string? narration = null,
            long? loanRequestId = null)
        {
            if (amount <= 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "A transfer must be for a positive amount.");
            }

            if (from.Balance < amount)
            {
                throw new InvalidOperationException($"Wallet {from.WalletIdentifier} has {from.Balance:N2}, which is less than {amount:N2}.");
            }

            from.Balance -= amount;
            from.ModifiedAt = DateTime.UtcNow;

            to.Balance += amount;
            to.ModifiedAt = DateTime.UtcNow;

            await _unitOfWork.WalletRepository.UpdateAsync(from);
            await _unitOfWork.WalletRepository.UpdateAsync(to);

            var transaction = new WalletTransaction
            {
                TransactAmount = amount,
                FromUserId = from.UserId,
                ToUserId = to.UserId,
                Type = type,
                Reference = reference,
                Narration = narration,
                LoanRequestId = loanRequestId,
                CreatedAt = DateTime.UtcNow,
                ModifiedAt = DateTime.UtcNow,
            };

            await _unitOfWork.WalletTransactionRepository.InsertAsync(transaction);

            Log.Information("Staged {Type} of {Amount} from {From} to {To}, ref {Reference}",
                type, amount, from.UserId, to.UserId, reference);

            return transaction;
        }

        public async Task<WalletTransaction> CreditAsync(
            Wallet wallet,
            decimal amount,
            WalletTransactionType type,
            string reference,
            string? narration = null)
        {
            if (amount <= 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), amount, "A credit must be for a positive amount.");
            }

            wallet.Balance += amount;
            wallet.ModifiedAt = DateTime.UtcNow;

            await _unitOfWork.WalletRepository.UpdateAsync(wallet);

            var transaction = new WalletTransaction
            {
                TransactAmount = amount,
                FromUserId = wallet.UserId,
                ToUserId = wallet.UserId,
                Type = type,
                Reference = reference,
                Narration = narration,
                CreatedAt = DateTime.UtcNow,
                ModifiedAt = DateTime.UtcNow,
            };

            await _unitOfWork.WalletTransactionRepository.InsertAsync(transaction);

            Log.Information("Staged {Type} of {Amount} into {Wallet}, ref {Reference}",
                type, amount, wallet.WalletIdentifier, reference);

            return transaction;
        }
    }
}
