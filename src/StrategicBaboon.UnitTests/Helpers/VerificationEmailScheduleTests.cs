using Application.Common.Helpers;

namespace StrategicBaboon.UnitTests.Helpers;

/// <summary>
/// The retry job wakes every five minutes and looks at everyone unverified. This schedule is
/// the only thing standing between that cadence and a mail loop, so the boundaries matter.
/// </summary>
[TestFixture]
public class VerificationEmailScheduleTests
{
    private static readonly DateTime Now = new(2026, 8, 16, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    public void An_address_that_has_never_been_sent_to_is_due_immediately()
    {
        // The registration email failed outright, or the user predates the job. Either way the
        // point of the sweep is to catch them.
        Assert.Multiple(() =>
        {
            Assert.That(VerificationEmailSchedule.IsDue(0, null, Now), Is.True);
            Assert.That(VerificationEmailSchedule.IsDue(0, Now.AddDays(-1), Now), Is.True);
        });
    }

    [Test]
    public void A_send_count_without_a_timestamp_is_treated_as_due()
    {
        // Defensive: rows written before LastSentAt existed have a count but no time. Sending
        // once more is the recoverable mistake; never sending again is not.
        Assert.That(VerificationEmailSchedule.IsDue(1, null, Now), Is.True);
    }

    [TestCase(1, 4, false, Description = "first retry waits 5 minutes")]
    [TestCase(1, 5, true)]
    [TestCase(2, 29, false, Description = "second waits 30 minutes")]
    [TestCase(2, 30, true)]
    [TestCase(3, 119, false, Description = "third waits 2 hours")]
    [TestCase(3, 120, true)]
    [TestCase(4, 719, false, Description = "fourth waits 12 hours")]
    [TestCase(4, 720, true)]
    public void Each_attempt_backs_further_off(int sendCount, int minutesSince, bool expected)
    {
        var lastSent = Now.AddMinutes(-minutesSince);

        Assert.That(VerificationEmailSchedule.IsDue(sendCount, lastSent, Now), Is.EqualTo(expected));
    }

    [Test]
    public void The_first_retry_is_quick_so_a_missed_signup_email_is_caught_fast()
    {
        // The case this job exists for: they registered, nothing arrived, and they are sitting
        // on the verify screen right now.
        Assert.That(VerificationEmailSchedule.IsDue(1, Now.AddMinutes(-5), Now), Is.True);
    }

    [TestCase(5)]
    [TestCase(6)]
    [TestCase(50)]
    public void Once_the_cap_is_reached_nothing_more_is_sent_however_long_it_has_been(int sendCount)
    {
        // An address that is never going to confirm has to be left alone, or the sending domain
        // ends up on a blocklist.
        Assert.Multiple(() =>
        {
            Assert.That(VerificationEmailSchedule.IsDue(sendCount, Now.AddYears(-1), Now), Is.False);
            Assert.That(VerificationEmailSchedule.NextDueAt(sendCount, Now.AddYears(-1)), Is.Null);
        });
    }

    [Test]
    public void The_whole_schedule_is_five_emails_over_about_fifteen_hours()
    {
        // Walks the schedule the way the job would, sending whenever due.
        var clock = Now;
        var sendCount = 1;              // registration sent the first
        DateTime? lastSent = clock;
        var sends = new List<TimeSpan>();

        // Step forward in the job's own five-minute ticks for a couple of days.
        for (var tick = 0; tick < 576; tick++)
        {
            clock = clock.AddMinutes(5);

            if (VerificationEmailSchedule.IsDue(sendCount, lastSent, clock))
            {
                sends.Add(clock - Now);
                sendCount++;
                lastSent = clock;
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(sendCount, Is.EqualTo(VerificationEmailSchedule.MaximumSends),
                "including the registration email");
            Assert.That(sends, Has.Count.EqualTo(4), "four retries after registration");
            Assert.That(sends.Last().TotalHours, Is.EqualTo(14.75).Within(0.5),
                "the last one lands around fifteen hours in, then it stops");
        });
    }

    [Test]
    public void NextDueAt_reports_when_the_following_email_is_expected()
    {
        Assert.That(VerificationEmailSchedule.NextDueAt(1, Now), Is.EqualTo(Now.AddMinutes(5)));
        Assert.That(VerificationEmailSchedule.NextDueAt(3, Now), Is.EqualTo(Now.AddHours(2)));
    }
}
