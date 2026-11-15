using Application.Common.Mapping;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;

namespace StrategicBaboon.UnitTests.Mapping;

/// <summary>
/// Seven handlers return loans through these mappings, so the numbers the client renders -
/// interest, outstanding, whether a loan is due - are decided here and nowhere else.
/// </summary>
[TestFixture]
public class LoanMappingsTests
{
    private static LoanRequest Loan(
        decimal amount = 100_000m,
        decimal toPayBack = 115_000m,
        decimal repaid = 0m,
        LoanApprovalStatus status = LoanApprovalStatus.Disbursed,
        int paybackInDays = 30) => new()
        {
            Id = 42,
            Amount = amount,
            AmountToPayBack = toPayBack,
            AmountRepaid = repaid,
            PaybackDate = DateTime.UtcNow.AddDays(paybackInDays),
            Status = status,
            LoanType = LoanTypes.Personal,
            LoanPurpose = "Restocking",
            UserId = "borrower-1",
            CreatedAt = DateTime.UtcNow.AddDays(-1),
        };

    [TestCase(100_000, 115_000, 15.00)]
    [TestCase(100_000, 100_000, 0.00)]
    [TestCase(50_000, 65_000, 30.00)]
    [TestCase(30_000, 40_000, 33.33)]
    public void Proposed_interest_is_the_markup_over_the_principal(decimal amount, decimal toPayBack, decimal expected)
    {
        Assert.That(LoanMappings.ProposedInterest(amount, toPayBack), Is.EqualTo(expected));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Proposed_interest_on_a_nonsense_principal_is_zero_rather_than_a_divide_by_zero(decimal amount)
    {
        Assert.That(LoanMappings.ProposedInterest(amount, 10_000m), Is.EqualTo(0m));
    }

    [Test]
    public void Outstanding_is_what_is_promised_less_what_has_come_back()
    {
        Assert.That(Loan(repaid: 50_000m).OutstandingAmount, Is.EqualTo(65_000m));
    }

    [Test]
    public void Outstanding_never_goes_negative()
    {
        // Repayment caps at the outstanding balance, but the entity should not be able to
        // report a negative debt even if a row is ever written past it.
        Assert.That(Loan(toPayBack: 100m, repaid: 500m).OutstandingAmount, Is.EqualTo(0m));
    }

    [TestCase(LoanApprovalStatus.Disbursed, -1, true, Description = "outstanding and past its date")]
    [TestCase(LoanApprovalStatus.PendingRepayment, 0, true, Description = "due today counts as due")]
    [TestCase(LoanApprovalStatus.Disbursed, 5, false, Description = "outstanding but not yet due")]
    [TestCase(LoanApprovalStatus.Repaid, -30, false, Description = "settled, however old")]
    [TestCase(LoanApprovalStatus.Initiated, -30, false, Description = "never funded")]
    public void A_loan_is_due_only_when_it_is_outstanding_and_the_date_has_arrived(
        LoanApprovalStatus status, int paybackInDays, bool expected)
    {
        Assert.That(Loan(status: status, paybackInDays: paybackInDays).IsDue(), Is.EqualTo(expected));
    }

    [Test]
    public void The_market_projection_carries_no_borrower_email()
    {
        var dto = Loan().ToMarketDto("Chidi Okeke");

        Assert.Multiple(() =>
        {
            Assert.That(dto.BorrowerName, Is.EqualTo("Chidi Okeke"));
            Assert.That(dto.AmountToPayBack, Is.EqualTo(115_000m));
            Assert.That(dto.ProposedInterest, Is.EqualTo(15.00m));
            Assert.That(dto.LoanType, Is.EqualTo(LoanTypes.Personal));
            // The type has no email property at all - that is the point of the fix.
            Assert.That(typeof(LoanRequestDto).GetProperty("InitiatedBy"), Is.Null);
        });
    }

    [Test]
    public void The_detail_projection_carries_the_repayment_position()
    {
        var dto = Loan(repaid: 50_000m, status: LoanApprovalStatus.PendingRepayment, paybackInDays: -2)
            .ToDetailsDto("Chidi Okeke");

        Assert.Multiple(() =>
        {
            Assert.That(dto.AmountRepaid, Is.EqualTo(50_000m));
            Assert.That(dto.OutstandingAmount, Is.EqualTo(65_000m));
            Assert.That(dto.IsDue, Is.True);
            Assert.That(dto.Status, Is.EqualTo(LoanApprovalStatus.PendingRepayment));
        });
    }

    [Test]
    public void The_lenders_projection_reports_what_is_left_to_collect()
    {
        var dto = Loan(repaid: 40_000m).ToFundedDto("Chidi Okeke");

        Assert.Multiple(() =>
        {
            Assert.That(dto.LoanId, Is.EqualTo(42));
            Assert.That(dto.Amount, Is.EqualTo(100_000m), "principal put in");
            Assert.That(dto.OutstandingAmount, Is.EqualTo(75_000m), "still to collect");
        });
    }

    [Test]
    public void FullName_survives_a_missing_user()
    {
        Assert.Multiple(() =>
        {
            Assert.That(LoanMappings.FullName(new ApplicationUser { FirstName = "Ada", LastName = "Lovelace" }),
                Is.EqualTo("Ada Lovelace"));
            Assert.That(LoanMappings.FullName(null), Is.EqualTo("Unknown"));
        });
    }
}
