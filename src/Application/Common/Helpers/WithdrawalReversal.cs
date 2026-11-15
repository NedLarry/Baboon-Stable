using Application.Services;
using Domain.Enums;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Serilog;

namespace Application.Common.Helpers
{
    /// <summary>
    /// Puts a failed withdrawal's money back - exactly once. Two roads lead here: the provider
    /// refusing the transfer on the spot, and the provider reporting later (by webhook) that it
    /// failed. The reversal's reference is derived from the withdrawal's, and is checked before
    /// crediting, so whichever arrives second, and every repeat of a webhook, is a no-op.
    /// Two reversals racing each other both write the same wallet row; its xmin concurrency
    /// token fails the second, which is retried and then finds the first.
    /// </summary>
    public static class WithdrawalReversal
    {
        public static string ReferenceFor(string withdrawalReference) => $"RVS-{withdrawalReference}";

        /// <returns>True if the money was put back now; false if it already had been.</returns>
        public static async Task<bool> ReverseAsync(
            IUnitOfworkRepository unitOfWork,
            IWalletLedgerService ledger,
            Wallet wallet,
            decimal amount,
            string withdrawalReference,
            string reason,
            CancellationToken cancellationToken)
        {
            var reversalReference = ReferenceFor(withdrawalReference);

            if (await unitOfWork.WalletTransactionRepository.AnyAsync(t => t.Reference == reversalReference))
            {
                Log.Information("Withdrawal {Reference} was already reversed", withdrawalReference);
                return false;
            }

            await unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                await ledger.CreditAsync(
                    wallet,
                    amount,
                    WalletTransactionType.Funding,
                    reversalReference,
                    $"Reversal of failed withdrawal {withdrawalReference}: {reason}");

                return await unitOfWork.CommitAsync();
            }, cancellationToken);

            Log.Information("Reversed failed withdrawal {Reference} of {Amount}: {Reason}", withdrawalReference, amount, reason);
            return true;
        }
    }
}
