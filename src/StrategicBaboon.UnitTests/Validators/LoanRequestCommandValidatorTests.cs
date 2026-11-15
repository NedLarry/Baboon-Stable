using Application.Common.Validators;
using Application.Features.Loans.Commands;
using Application.Features.Loans.Queries;
using Domain.Enums;
using FluentValidation.Results;

namespace StrategicBaboon.UnitTests.Validators;

/// <summary>
/// The apply form's guard rail. AmountToPayBack in particular is newly persisted, so it is
/// worth insisting the number reaching the column makes sense.
/// </summary>
[TestFixture]
public class LoanRequestCommandValidatorTests
{
    private LoanRequestCommandValidator _validator = null!;

    [SetUp]
    public void SetUp() => _validator = new LoanRequestCommandValidator();

    private static LoanRequestCommand Valid() => new()
    {
        Amount = 100_000m,
        AmountToPayBack = 115_000m,
        PaybackDate = DateTime.UtcNow.AddDays(30),
        LoanPurpose = "Restocking inventory",
        LoanType = LoanTypes.Personal,
    };

    private static bool Failed(ValidationResult result, string property) =>
        result.Errors.Any(e => e.PropertyName == property);

    [Test]
    public void A_well_formed_request_passes()
    {
        Assert.That(_validator.Validate(Valid()).IsValid, Is.True);
    }

    [Test]
    public void The_clients_own_loan_type_labels_pass()
    {
        var command = Valid();
        command.LoanType = "Personal-Loan";

        Assert.That(_validator.Validate(command).IsValid, Is.True);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void An_amount_of_nothing_is_rejected(decimal amount)
    {
        var command = Valid();
        command.Amount = amount;

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.Amount)), Is.True);
    }

    [Test]
    public void The_maximum_amount_is_allowed()
    {
        var command = Valid();
        command.Amount = LoanLimits.MaximumRequestAmount;
        command.AmountToPayBack = LoanLimits.MaximumRequestAmount;

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.Amount)), Is.False);
    }

    [TestCase(100_000.01)]
    [TestCase(150_000)]
    [TestCase(1_000_000)]
    public void An_amount_above_the_maximum_is_rejected(decimal amount)
    {
        var command = Valid();
        command.Amount = amount;
        command.AmountToPayBack = amount;

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.Amount)), Is.True);
    }

    [Test]
    public void Paying_back_less_than_you_borrowed_is_rejected()
    {
        var command = Valid();
        command.AmountToPayBack = 90_000m;

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.AmountToPayBack)), Is.True);
    }

    [Test]
    public void Paying_back_exactly_what_you_borrowed_is_allowed()
    {
        // A zero-interest loan is a real product, not a mistake.
        var command = Valid();
        command.AmountToPayBack = command.Amount;

        Assert.That(_validator.Validate(command).IsValid, Is.True);
    }

    [TestCase(-1, Description = "in the past")]
    [TestCase(0, Description = "today")]
    [TestCase(3, Description = "inside the minimum term")]
    [TestCase(400, Description = "beyond the maximum term")]
    public void A_payback_date_outside_the_allowed_window_is_rejected(int days)
    {
        var command = Valid();
        command.PaybackDate = DateTime.UtcNow.AddDays(days);

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.PaybackDate)), Is.True);
    }

    [TestCase(7, Description = "the earliest allowed")]
    [TestCase(365, Description = "the latest allowed")]
    public void The_boundaries_of_the_window_are_allowed(int days)
    {
        var command = Valid();
        command.PaybackDate = DateTime.UtcNow.AddDays(days);

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.PaybackDate)), Is.False);
    }

    [TestCase("Mortgage")]
    [TestCase("Business")]
    [TestCase("Emergency-Loan")]
    [TestCase("")]
    [TestCase(null)]
    public void An_unknown_loan_type_is_rejected(string? loanType)
    {
        var command = Valid();
        command.LoanType = loanType;

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.LoanType)), Is.True);
    }

    [TestCase("")]
    [TestCase(null)]
    public void A_missing_purpose_is_rejected(string? purpose)
    {
        var command = Valid();
        command.LoanPurpose = purpose;

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.LoanPurpose)), Is.True);
    }

    [Test]
    public void An_overlong_purpose_is_rejected()
    {
        var command = Valid();
        command.LoanPurpose = new string('x', 501);

        Assert.That(Failed(_validator.Validate(command), nameof(LoanRequestCommand.LoanPurpose)), Is.True);
    }
}
