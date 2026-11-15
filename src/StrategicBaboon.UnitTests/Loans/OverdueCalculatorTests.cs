using Application.Common.Loans;

namespace StrategicBaboon.UnitTests.Loans;

/// <summary>
/// Every figure a borrower is chased for comes out of this class, so it is asserted directly
/// rather than by running a background job and waiting to see what arrives.
/// </summary>
[TestFixture]
public class OverdueCalculatorTests
{
    private static LoanScheduleOptions Options() => new()
    {
        OverDuePercentage = 0.005m,
        OverdueAccrualWorkingDays = 5,
        BlacklistAfterDaysOverdue = 1,
        DueReminderDays = new[] { 7, 3 },
        FinalReminderHours = 24,
    };

    // Monday 17 August 2026, so weekday arithmetic below is readable.
    private static readonly DateTime Monday = new(2026, 8, 17, 9, 0, 0, DateTimeKind.Utc);

    // ---- working days ------------------------------------------------------------------

    [Test]
    public void A_working_week_counts_five_days_not_seven()
    {
        // Monday to the following Monday spans seven calendar days but five working ones.
        Assert.That(OverdueCalculator.WorkingDaysBetween(Monday, Monday.AddDays(7)), Is.EqualTo(5));
    }

    [Test]
    public void A_weekend_accrues_nothing()
    {
        var friday = Monday.AddDays(4);

        // Friday to Sunday is two calendar days and no working ones.
        Assert.That(OverdueCalculator.WorkingDaysBetween(friday, friday.AddDays(2)), Is.Zero);
    }

    [TestCase(0)]
    [TestCase(-3)]
    public void A_date_that_has_not_arrived_accrues_nothing(int offsetDays)
    {
        Assert.That(OverdueCalculator.WorkingDaysBetween(Monday, Monday.AddDays(offsetDays)), Is.Zero);
    }

    [TestCase(DayOfWeek.Saturday, false)]
    [TestCase(DayOfWeek.Sunday, false)]
    [TestCase(DayOfWeek.Monday, true)]
    [TestCase(DayOfWeek.Friday, true)]
    public void Weekends_are_not_working_days(DayOfWeek day, bool expected)
    {
        var date = Monday;
        while (date.DayOfWeek != day) date = date.AddDays(1);

        Assert.That(OverdueCalculator.IsWorkingDay(date), Is.EqualTo(expected));
    }

    // ---- compounding -------------------------------------------------------------------

    [Test]
    public void At_the_configured_rate_the_full_five_day_penalty_is_small()
    {
        // Documents the real magnitude rather than assuming it. 0.005% per working day on a
        // 115,000 balance is 5.75 a day, so the entire five-day window comes to 28.75 - and
        // the compounding excess over simple interest is about a third of a kobo, which rounds
        // away entirely. If the intent was a penalty with teeth, OverDuePercentage wants to be
        // 0.5 rather than 0.005.
        var charge = OverdueCalculator.AccruedCharge(115_000m, Options().DailyRate, 5);

        Assert.That(charge, Is.EqualTo(28.75m));
    }

    [Test]
    public void The_charge_compounds_rather_than_adding_a_flat_rate_each_day()
    {
        // Proven at a rate large enough for the difference to survive rounding to kobo: at 5% a
        // day, five days of compounding is visibly more than five flat charges. The configured
        // rate is far too small to distinguish the two, so testing it there would prove nothing
        // about the algorithm.
        const decimal Balance = 100_000m;
        const decimal Rate = 0.05m;

        var compounded = OverdueCalculator.AccruedCharge(Balance, Rate, 5);
        var simple = Balance * Rate * 5;

        Assert.That(compounded, Is.GreaterThan(simple));
        Assert.That(compounded, Is.EqualTo(27_628.16m).Within(0.01m), "100,000 x 1.05^5 - 100,000");
    }

    [Test]
    public void The_configured_percentage_is_read_as_a_percent_not_a_fraction()
    {
        // The setting says 0.005 meaning 0.005%. Reading it as a raw fraction would charge
        // 0.5% a day - a hundred times too much - and nobody would notice until a borrower did.
        var options = Options();

        Assert.That(options.DailyRate, Is.EqualTo(0.00005m));
        Assert.That(OverdueCalculator.AccruedCharge(100_000m, options.DailyRate, 1), Is.EqualTo(5.00m));
    }

    [Test]
    public void One_days_charge_is_the_rate_times_the_balance()
    {
        Assert.That(OverdueCalculator.AccruedCharge(115_000m, Options().DailyRate, 1), Is.EqualTo(5.75m));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void No_days_means_no_charge(int days)
    {
        Assert.That(OverdueCalculator.AccruedCharge(115_000m, Options().DailyRate, days), Is.Zero);
    }

    [Test]
    public void A_settled_balance_accrues_nothing()
    {
        Assert.That(OverdueCalculator.AccruedCharge(0m, Options().DailyRate, 5), Is.Zero);
    }

    [Test]
    public void The_compounded_balance_is_the_original_plus_the_charge()
    {
        var options = Options();
        var balance = OverdueCalculator.CompoundedBalance(115_000m, options.DailyRate, 5);
        var charge = OverdueCalculator.AccruedCharge(115_000m, options.DailyRate, 5);

        Assert.That(balance, Is.EqualTo(115_000m + charge));
    }

    [Test]
    public void Money_is_rounded_to_kobo_not_carried_at_full_precision()
    {
        var charge = OverdueCalculator.AccruedCharge(115_000m, Options().DailyRate, 5);

        Assert.That(decimal.Round(charge, 2), Is.EqualTo(charge), "should already be rounded to 2dp");
    }

    // ---- reminder tiers ----------------------------------------------------------------

    [TestCase(7, DueReminderTier.SevenDays)]
    [TestCase(3, DueReminderTier.ThreeDays)]
    [TestCase(5, DueReminderTier.None, Description = "not a configured tier")]
    [TestCase(30, DueReminderTier.None)]
    public void A_loan_falls_into_the_tier_matching_its_days_remaining(int daysOut, DueReminderTier expected)
    {
        var payback = Monday.AddDays(daysOut);

        Assert.That(OverdueCalculator.TierFor(payback, Monday, Options()), Is.EqualTo(expected));
    }

    [TestCase(1, Description = "an hour out")]
    [TestCase(12, Description = "half a day out")]
    [TestCase(24, Description = "exactly at the window edge")]
    public void Inside_the_final_window_the_twenty_four_hour_tier_wins(int hoursOut)
    {
        var payback = Monday.AddHours(hoursOut);

        Assert.That(OverdueCalculator.TierFor(payback, Monday, Options()),
            Is.EqualTo(DueReminderTier.TwentyFourHours));
    }

    [Test]
    public void Just_outside_the_final_window_is_not_the_final_tier()
    {
        // 25 hours out is more than a day but not a configured day-tier, so nothing is due yet.
        Assert.That(OverdueCalculator.TierFor(Monday.AddHours(25), Monday, Options()),
            Is.EqualTo(DueReminderTier.None));
    }

    [Test]
    public void A_loan_three_and_a_bit_days_out_still_gets_the_three_day_notice()
    {
        // Whole days remaining, so a payback date at 09:00 in three days is a three-day notice
        // even when "now" is later in the day than that.
        var payback = Monday.Date.AddDays(3).AddHours(9);
        var now = Monday.Date.AddHours(14);

        Assert.That(OverdueCalculator.TierFor(payback, now, Options()), Is.EqualTo(DueReminderTier.ThreeDays));
    }

    [Test]
    public void A_loan_already_past_due_gets_no_reminder()
    {
        // Past due belongs to the overdue job, which chases rather than reminds.
        Assert.That(OverdueCalculator.TierFor(Monday.AddHours(-1), Monday, Options()),
            Is.EqualTo(DueReminderTier.None));
    }

    // ---- days overdue ------------------------------------------------------------------

    [TestCase(0, 0, Description = "due today is not yet overdue")]
    [TestCase(-1, 1)]
    [TestCase(-5, 5)]
    [TestCase(3, 0, Description = "not due yet")]
    public void Days_overdue_counts_whole_days_past_the_payback_date(int paybackOffset, int expected)
    {
        Assert.That(OverdueCalculator.DaysOverdue(Monday.AddDays(paybackOffset), Monday), Is.EqualTo(expected));
    }
}
