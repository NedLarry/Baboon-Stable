using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domain.Persistence.Entities
{
    /// <summary>
    /// The PIN a user confirms money movements with.
    /// </summary>
    /// <remarks>
    /// <see cref="Base.Base"/> already supplies CreatedAt and ModifiedAt, so those are not
    /// redeclared here - a second CreatedAt would hide the inherited one and leave EF and the
    /// application disagreeing about which property the column belongs to.
    /// <para>
    /// Only a hash is stored, and the lockout fields are load-bearing rather than decoration:
    /// a four digit PIN is ten thousand guesses, which is minutes of scripted requests without
    /// something to stop them.
    /// </para>
    /// </remarks>
    public class TransactionPin : Base.Base
    {
        public string UserId { get; set; }

        /// <summary>PBKDF2 hash of the PIN. The PIN itself is never stored or logged.</summary>
        public string PinHash { get; set; }

        /// <summary>Consecutive wrong attempts. Reset to zero by a correct one.</summary>
        public int FailedAttempts { get; set; }

        /// <summary>Set once <see cref="FailedAttempts"/> hits the limit; null when not locked.</summary>
        public DateTime? LockedOutUntil { get; set; }

        /// <summary>Last time the PIN was accepted, for the user's own security review.</summary>
        public DateTime? LastUsedAt { get; set; }

        [ForeignKey(nameof(UserId))]
        public ApplicationUser User { get; set; }
    }
}
