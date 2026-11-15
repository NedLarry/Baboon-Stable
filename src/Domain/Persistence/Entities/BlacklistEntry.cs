using Microsoft.EntityFrameworkCore;
using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domain.Persistence.Entities
{
    /// <summary>
    /// A record of why a user was blacklisted, and by what.
    /// </summary>
    /// <remarks>
    /// <see cref="ApplicationUser.IsBlacklisted"/> stays as the flag every eligibility check
    /// reads - it has to be cheap. This table is the reason behind the flag: which loan, how much
    /// was outstanding, when, and whether it was later lifted. A boolean on the user can say that
    /// someone is barred but never why, and "why" is the first thing anyone asks.
    /// <para>
    /// A user can appear here more than once. Entries are kept after being lifted rather than
    /// deleted, so a repeat defaulter is visible as one.
    /// </para>
    /// </remarks>
    public class BlacklistEntry : Base.Base
    {
        public string UserId { get; set; }

        /// <summary>Denormalised, so the entry still reads if the account is removed.</summary>
        public string? UserEmail { get; set; }

        public string Reason { get; set; }

        /// <summary>The loan that caused it, where there was one.</summary>
        public long? LoanRequestId { get; set; }

        /// <summary>What was owed at the moment of blacklisting.</summary>
        [Precision(18, 2)]
        public decimal? AmountOutstanding { get; set; }

        /// <summary>How many days past the payback date the loan had gone.</summary>
        public int DaysOverdue { get; set; }

        /// <summary>Null while the user is still barred.</summary>
        public DateTime? LiftedAt { get; set; }

        public string? LiftedBy { get; set; }

        public string? LiftedReason { get; set; }

        [NotMapped]
        public bool IsActive => LiftedAt is null;
    }
}
