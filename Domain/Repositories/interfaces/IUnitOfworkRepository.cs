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

        ILoanRequestRepository LoanRequestRepository { get; }

        IEmailVerificationRepository EmailVerificationRepository { get; }

        IWalletRepository WalletRepository { get; }

        IWalletTransactionRepository WalletTransactionRepository { get; }

        IWalletAccountRepository WalletAccountRepository { get; }
    }
}
