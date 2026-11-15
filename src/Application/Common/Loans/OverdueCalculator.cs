namespace Application.Common.Loans
{
    /// <summary>Which reminder, if any, a loan is due for right now.</summary>
    public enum DueReminderTier
    {
        None = 0,
        SevenDays = 1,
        ThreeDays = 2,
        TwentyFourHours = 3,
    }

    /// <summary>
    /// The arithmetic behind due reminders and overdue penalties.
    /// </summary>
    /// <remarks>
    /// Deliberately pure: no database, no clock of its own, no configuration lookups. Every
    /// figure a borrower is chased for comes out of here, so it needs to be assertable directly
    /// rather than only observable by running a background job and waiting.
    /// </remarks>
    public static class OverdueCalculator
    {
        /// <summary>
        /// Working days between two dates, counting the later one. Weekends do not accrue,
        /// which is what "five working days" was specified to mean.
        /// </summary>
        public static int WorkingDaysBetween(DateTime from, DateTime to)
        {
            if (to.Date <= from.Date)
            {
                return 0;
            }

            var days = 0;

            for (var day = from.Date.AddDays(1); day <= to.Date; day = day.AddDays(1))
            {
                if (IsWorkingDay(day))
                {
                    days++;
                }
            }

            return days;
        }

        public static bool IsWorkingDay(DateTime day) =>
            day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

        /// <summary>
        /// The balance after <paramref name="workingDays"/> of compounding at
        /// <paramref name="dailyRate"/> (a fraction, so 0.00005 for 0.005%).
        /// </summary>
        public static decimal CompoundedBalance(decimal balance, decimal dailyRate, int workingDays)
        {
            if (balance <= 0m || workingDays <= 0 || dailyRate <= 0m)
            {
                return decimal.Round(Math.Max(0m, balance), 2);
            }

            var compounded = balance;

            // Iterated rather than Math.Pow: the rate is a decimal and going through double
            // loses cents on large balances, which is exactly the sort of drift nobody notices
            // until a borrower disputes the figure.
            for (var day = 0; day < workingDays; day++)
            {
                compounded += compounded * dailyRate;
            }

            return decimal.Round(compounded, 2);
        }

        /// <summary>The penalty alone, i.e. the compounded balance less what was already owed.</summary>
        public static decimal AccruedCharge(decimal balance, decimal dailyRate, int workingDays) =>
            decimal.Round(CompoundedBalance(balance, dailyRate, workingDays) - balance, 2);

        /// <summary>
        /// Which reminder a loan falls into, given how far off its payback date is. Returns the
        /// most urgent tier that applies, so a loan inside the final window is not also treated as a
        /// three-day reminder.
        /// </summary>
        public static DueReminderTier TierFor(DateTime paybackDate, DateTime now, LoanScheduleOptions options)
        {
            if (paybackDate <= now)
            {
                return DueReminderTier.None;
            }

            if (paybackDate - now <= TimeSpan.FromHours(options.FinalReminderHours))
            {
                return DueReminderTier.TwentyFourHours;
            }

            // Whole days remaining, so a loan 3.4 days out still counts as the three-day notice.
            var daysOut = (int)Math.Floor((paybackDate.Date - now.Date).TotalDays);

            if (options.DueReminderDays.Contains(daysOut))
            {
                return daysOut >= 7 ? DueReminderTier.SevenDays : DueReminderTier.ThreeDays;
            }

            return DueReminderTier.None;
        }

        /// <summary>Whole days a loan is past its payback date; zero if it is not yet due.</summary>
        public static int DaysOverdue(DateTime paybackDate, DateTime now) =>
            now.Date <= paybackDate.Date ? 0 : (int)(now.Date - paybackDate.Date).TotalDays;
    }
}
