namespace Application.Common.Helpers
{
    /// <summary>
    /// Decides when an unverified address is due another verification email.
    /// </summary>
    /// <remarks>
    /// The retry job wakes every five minutes and looks at everyone who has not confirmed. That
    /// cadence is what makes a bounced or missed sign-up email get picked up quickly, but on its
    /// own it would mail the same person twelve times an hour forever. This backs the retries off
    /// and stops after <see cref="MaximumSends"/> so an address that is never going to confirm is
    /// eventually left alone.
    /// <para>
    /// The first send happens at registration. From there the job fills in the gaps below, which
    /// works out as five emails spread over about fifteen hours.
    /// </para>
    /// </remarks>
    public static class VerificationEmailSchedule
    {
        /// <summary>Total emails per address, the registration one included.</summary>
        public const int MaximumSends = 5;

        /// <summary>
        /// Gap required before the next send, indexed by how many have already gone out. The
        /// first retry is deliberately short - that is the "they never got the sign-up email"
        /// case, and it is the one worth catching fast.
        /// </summary>
        private static readonly TimeSpan[] Backoff =
        {
            TimeSpan.FromMinutes(5),
            TimeSpan.FromMinutes(30),
            TimeSpan.FromHours(2),
            TimeSpan.FromHours(12),
        };

        /// <summary>
        /// Whether another email should go out now.
        /// </summary>
        /// <param name="sendCount">Emails already sent to this address.</param>
        /// <param name="lastSentAt">When the last one went out; null if none ever has.</param>
        /// <param name="asOf">Current time, injected so the schedule is testable.</param>
        public static bool IsDue(int sendCount, DateTime? lastSentAt, DateTime asOf)
        {
            if (sendCount >= MaximumSends)
            {
                return false;
            }

            // Never sent - the registration email failed outright, or predates this job.
            if (sendCount <= 0 || lastSentAt is null)
            {
                return true;
            }

            return asOf - lastSentAt.Value >= Backoff[Math.Min(sendCount - 1, Backoff.Length - 1)];
        }

        /// <summary>
        /// When the next email is due, or null once the address has had its last one. Used for
        /// logging and diagnostics rather than control flow.
        /// </summary>
        public static DateTime? NextDueAt(int sendCount, DateTime? lastSentAt)
        {
            if (sendCount >= MaximumSends)
            {
                return null;
            }

            if (sendCount <= 0 || lastSentAt is null)
            {
                return DateTime.UtcNow;
            }

            return lastSentAt.Value + Backoff[Math.Min(sendCount - 1, Backoff.Length - 1)];
        }
    }
}
