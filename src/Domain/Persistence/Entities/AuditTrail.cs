using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using System;

namespace Domain.Persistence.Entities
{
    /// <summary>
    /// An immutable record of something that mattered: who did it, from where, to what, and
    /// whether it worked.
    /// </summary>
    /// <remarks>
    /// Written once and never updated. The actor is captured as plain strings rather than a
    /// foreign key on purpose - an audit trail that loses its rows when a user is deleted is not
    /// an audit trail, and deleting the evidence is exactly what someone covering their tracks
    /// would do.
    /// <para>
    /// Nothing secret goes in here. PINs, passwords and tokens are redacted before the snapshot
    /// is written, because this table is the one most likely to be exported to an auditor.
    /// </para>
    /// </remarks>
    public class AuditTrail : Base.Base
    {
        /// <summary>What was attempted, e.g. <c>Loan.Repay</c>. Stable enough to filter on.</summary>
        public string Action { get; set; }

        public AuditOutcome Outcome { get; set; }

        // ---- actor, denormalised so the row survives the user ----

        public string? UserId { get; set; }

        public string? UserEmail { get; set; }

        public string? UserRoles { get; set; }

        // ---- where it came from ----

        public string? IpAddress { get; set; }

        public string? UserAgent { get; set; }

        public string? HttpMethod { get; set; }

        public string? Path { get; set; }

        /// <summary>Ties an audit row to the request's log lines.</summary>
        public string? CorrelationId { get; set; }

        // ---- what it touched ----

        public string? EntityType { get; set; }

        public string? EntityId { get; set; }

        /// <summary>Set for anything that moved money, so value can be reported on directly.</summary>
        [Precision(18, 2)]
        public decimal? Amount { get; set; }

        /// <summary>The transaction reference, where one was produced.</summary>
        public string? Reference { get; set; }

        // ---- outcome detail ----

        /// <summary>The message the caller was given, or the reason it was refused.</summary>
        public string? StatusMessage { get; set; }

        /// <summary>Redacted JSON of the request. Never contains a PIN, password or token.</summary>
        public string? RequestSnapshot { get; set; }

        public int DurationMs { get; set; }
    }
}
