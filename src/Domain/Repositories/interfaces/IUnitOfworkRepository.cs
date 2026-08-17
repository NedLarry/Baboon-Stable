using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Repositories.interfaces
{
    public interface IUnitOfworkRepository
    {
        Task<bool> CommitAsync();

        /// <summary>
        /// Runs <paramref name="operation"/> inside a database transaction, committing on
        /// success and rolling back on any exception. Money moving between two wallets writes
        /// several rows that are only correct together - a debit that commits without its
        /// matching credit is money destroyed.
        /// </summary>
        Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default);

        ILoanRequestRepository LoanRequestRepository { get; }

        IEmailVerificationRepository EmailVerificationRepository { get; }

        IWalletRepository WalletRepository { get; }

        IWalletTransactionRepository WalletTransactionRepository { get; }

        IWalletAccountRepository WalletAccountRepository { get; }

        IBankRepository BankRepository { get; }

        ITransactionPinRepository TransactionPinRepository { get; }

        IAuditTrailRepository AuditTrailRepository { get; }
    }
}
