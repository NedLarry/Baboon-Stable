using Application.Common.Validators;
using Application.Features.Onboarding.Command;
using Domain.Enums;
using FluentValidation.Results;

namespace StrategicBaboon.UnitTests.Validators;

[TestFixture]
public class RegisterUserCommandValidatorTests
{
    private RegisterUserCommandValidator _validator = null!;

    [SetUp]
    public void SetUp() => _validator = new RegisterUserCommandValidator();

    private static RegisterUserCommand Valid() => new()
    {
        FirstName = "Ada",
        LastName = "Okonkwo",
        Email = "ada@example.com",
        Password = "Password123",
        PhoneNumber = "08012345678",
        StateOfResidence = "Lagos",
        EmploymentStatus = "Self-employed",
        Role = UserRole.Loanee,
    };

    private static bool Failed(ValidationResult result, string property) =>
        result.Errors.Any(e => e.PropertyName == property);

    [Test]
    public void The_payload_the_registration_form_actually_sends_passes()
    {
        // This is the regression that matters: the form's local-format phone number used to
        // fail here, so no one could register from the live client at all.
        Assert.That(_validator.Validate(Valid()).IsValid, Is.True);
    }

    [Test]
    public void An_international_phone_number_also_passes()
    {
        var command = Valid();
        command.PhoneNumber = "+2348012345678";

        Assert.That(_validator.Validate(command).IsValid, Is.True);
    }

    [TestCase("12345")]
    [TestCase("")]
    [TestCase("not a number")]
    public void An_unusable_phone_number_is_rejected(string phoneNumber)
    {
        var command = Valid();
        command.PhoneNumber = phoneNumber;

        Assert.That(Failed(_validator.Validate(command), nameof(RegisterUserCommand.PhoneNumber)), Is.True);
    }

    [TestCase("not-an-email")]
    [TestCase("")]
    public void A_bad_email_is_rejected(string email)
    {
        var command = Valid();
        command.Email = email;

        Assert.That(Failed(_validator.Validate(command), nameof(RegisterUserCommand.Email)), Is.True);
    }

    [Test]
    public void A_role_outside_the_enum_is_rejected()
    {
        // Admin is seeded, never self-assigned, so it is deliberately absent from UserRole -
        // this guards against a caller posting an ordinal that is not one of the two.
        var command = Valid();
        command.Role = (UserRole)99;

        Assert.That(Failed(_validator.Validate(command), nameof(RegisterUserCommand.Role)), Is.True);
    }

    [TestCase(UserRole.Loaner)]
    [TestCase(UserRole.Loanee)]
    public void Both_real_roles_are_accepted(UserRole role)
    {
        var command = Valid();
        command.Role = role;

        Assert.That(_validator.Validate(command).IsValid, Is.True);
    }

    [Test]
    public void The_optional_profile_fields_may_be_omitted()
    {
        // The form collects them, but a registration should not fail over a detail the user
        // can fill in later from their profile.
        var command = Valid();
        command.StateOfResidence = null;
        command.EmploymentStatus = null;

        Assert.That(_validator.Validate(command).IsValid, Is.True);
    }

    [Test]
    public void An_overlong_profile_field_is_rejected()
    {
        var command = Valid();
        command.StateOfResidence = new string('x', 101);

        Assert.That(Failed(_validator.Validate(command), nameof(RegisterUserCommand.StateOfResidence)), Is.True);
    }
}
