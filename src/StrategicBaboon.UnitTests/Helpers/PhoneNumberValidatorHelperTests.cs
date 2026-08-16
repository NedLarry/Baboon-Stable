using Zedvance.Services.Identity.Application.Helpers;

namespace StrategicBaboon.UnitTests.Helpers;

/// <summary>
/// Regression cover for the bug that rejected every registration from the live form: the
/// validator prefixed a "+" and parsed, so the local number users actually type,
/// "08012345678", became "+08012345678" - a number in no country at all.
/// </summary>
[TestFixture]
public class PhoneNumberValidatorHelperTests
{
    [TestCase("08012345678", Description = "local, as the registration form collects it")]
    [TestCase("08099887766")]
    [TestCase("+2348012345678", Description = "international with a plus")]
    [TestCase("2348012345678", Description = "international without a plus, as the seeder stores it")]
    [TestCase("  08012345678  ", Description = "surrounding whitespace")]
    public void Valid_Nigerian_numbers_are_accepted_in_every_form_the_client_sends(string number)
    {
        Assert.That(PhoneNumberValidatorHelper.CustomerPhoneMustBeValid(number), Is.True);
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase(null)]
    [TestCase("12345")]
    [TestCase("not a phone number")]
    [TestCase("080123456789012")]
    public void Invalid_input_is_rejected(string? number)
    {
        Assert.That(PhoneNumberValidatorHelper.CustomerPhoneMustBeValid(number!), Is.False);
    }

    [TestCase("08012345678", "2348012345678")]
    [TestCase("+2348012345678", "2348012345678")]
    [TestCase("2348012345678", "2348012345678")]
    [TestCase("0801-234-5678", "2348012345678")]
    public void StripNumber_normalises_every_form_to_the_same_stored_value(string input, string expected)
    {
        // The old version chopped the first character off whatever it was handed, so a local
        // number lost its leading zero and an international one lost its leading 2.
        Assert.That(PhoneNumberValidatorHelper.stripNumber(input), Is.EqualTo(expected));
    }

    [Test]
    public void StripNumber_returns_null_for_nothing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PhoneNumberValidatorHelper.stripNumber(null!), Is.Null);
            Assert.That(PhoneNumberValidatorHelper.stripNumber("   "), Is.Null);
        });
    }

    [Test]
    public void StripNumber_keeps_the_digits_of_an_unparseable_number_rather_than_losing_it()
    {
        Assert.That(PhoneNumberValidatorHelper.stripNumber("abc-123-def"), Is.EqualTo("123"));
    }

    [Test]
    public void A_validated_number_always_normalises_to_something_storable()
    {
        // The pairing that matters in practice: anything the validator lets through must come
        // out of stripNumber as digits, because that is what lands on the user record.
        const string asTyped = "08031000001";

        Assert.That(PhoneNumberValidatorHelper.CustomerPhoneMustBeValid(asTyped), Is.True);
        Assert.That(PhoneNumberValidatorHelper.stripNumber(asTyped), Does.Match(@"^\d+$"));
    }
}
