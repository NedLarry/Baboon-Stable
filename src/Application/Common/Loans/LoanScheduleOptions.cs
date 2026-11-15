namespace Application.Common.Loans
{
    /// <summary>
    /// The "Loans" section of configuration, bound once so jobs and services read the same
    /// numbers rather than each parsing configuration keys their own way.
    /// </summary>
    public class LoanScheduleOptions
    {
        public const string SectionName = "Loans";

        /// <summary>
        /// Daily penalty as a <b>percent</b>: 0.005 means 0.005% per working day, not 0.5%.
        /// Worth being explicit about - on a 115,000 balance that is about 5.75 a day, so if the
        /// intent was half a percent this wants to be 0.5.
        /// </summary>
        public decimal OverDuePercentage { get; set; } = 0.005m;

        /// <summary>Working days the penalty compounds for before the total is frozen.</summary>
        public int OverdueAccrualWorkingDays { get; set; } = 5;

        /// <summary>Days past the payback date before the borrower is blacklisted.</summary>
        public int BlacklistAfterDaysOverdue { get; set; } = 1;

        /// <summary>Days before the payback date that a reminder goes out.</summary>
        public int[] DueReminderDays { get; set; } = { 7, 3 };

        /// <summary>
        /// Hours before the payback date for the final reminder. The tier is named
        /// <c>TwentyFourHours</c> after this default; change the value and the name goes stale,
        /// so rename the tier and its column too rather than leaving them disagreeing.
        /// </summary>
        public int FinalReminderHours { get; set; } = 24;

        /// <summary>The rate as a fraction, which is what the arithmetic actually needs.</summary>
        public decimal DailyRate => OverDuePercentage / 100m;
    }
}
