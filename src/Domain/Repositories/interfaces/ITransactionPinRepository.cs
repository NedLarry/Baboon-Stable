using Domain.Persistence.Entities;

namespace Domain.Repositories.interfaces
{
    public interface ITransactionPinRepository : IRepository<TransactionPin>
    {
        /// <summary>The user's PIN record, or null if they have never set one.</summary>
        Task<TransactionPin?> GetForUserAsync(string userId);

        /// <summary>
        /// Whether a PIN exists, without loading the hash. Used by the eligibility and loan
        /// request paths, which only need to know that one is set.
        /// </summary>
        Task<bool> ExistsForUserAsync(string userId);
    }

}
