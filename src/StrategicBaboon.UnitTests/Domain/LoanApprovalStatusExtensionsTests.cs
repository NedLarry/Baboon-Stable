using Domain.Enums;

namespace StrategicBaboon.UnitTests.Domain;

/// <summary>
/// Every query that asks "what is owed" routes through IsOutstanding, so the five statuses
/// have to partition cleanly. These pin the partition rather than the individual answers.
/// </summary>
[TestFixture]
public class LoanApprovalStatusExtensionsTests
{
    [TestCase(LoanApprovalStatus.Disbursed)]
    [TestCase(LoanApprovalStatus.PendingRepayment)]
    public void Disbursed_and_part_paid_loans_are_outstanding(LoanApprovalStatus status)
    {
        Assert.That(status.IsOutstanding(), Is.True);
    }

    [TestCase(LoanApprovalStatus.Initiated)]
    [TestCase(LoanApprovalStatus.Approved)]
    [TestCase(LoanApprovalStatus.Repaid)]
    public void Unfunded_and_settled_loans_are_not_outstanding(LoanApprovalStatus status)
    {
        Assert.That(status.IsOutstanding(), Is.False);
    }

    [TestCase(LoanApprovalStatus.Disbursed)]
    [TestCase(LoanApprovalStatus.PendingRepayment)]
    [TestCase(LoanApprovalStatus.Repaid)]
    public void Money_has_moved_for_a_funded_loan(LoanApprovalStatus status)
    {
        Assert.That(status.IsFunded(), Is.True);
    }

    [TestCase(LoanApprovalStatus.Initiated)]
    [TestCase(LoanApprovalStatus.Approved)]
    public void Money_has_not_moved_before_disbursement(LoanApprovalStatus status)
    {
        // Approved means a lender said yes, not that they paid. Counting it as borrowed is
        // what made the dashboard's total include requests nobody had funded.
        Assert.That(status.IsFunded(), Is.False);
    }

    [Test]
    public void Outstanding_is_a_subset_of_funded()
    {
        foreach (var status in Enum.GetValues<LoanApprovalStatus>().Where(s => s.IsOutstanding()))
        {
            Assert.That(status.IsFunded(), Is.True, $"{status} is outstanding but not funded");
        }
    }

    [Test]
    public void Stored_ordinals_do_not_move()
    {
        // These are persisted as integers. Reordering the enum would silently reinterpret
        // every existing row.
        Assert.Multiple(() =>
        {
            Assert.That((int)LoanApprovalStatus.Initiated, Is.EqualTo(0));
            Assert.That((int)LoanApprovalStatus.Approved, Is.EqualTo(1));
            Assert.That((int)LoanApprovalStatus.Disbursed, Is.EqualTo(2));
            Assert.That((int)LoanApprovalStatus.PendingRepayment, Is.EqualTo(3));
            Assert.That((int)LoanApprovalStatus.Repaid, Is.EqualTo(4));
        });
    }
}
