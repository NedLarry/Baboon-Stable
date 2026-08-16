using Domain.Enums;

namespace StrategicBaboon.UnitTests.Domain;

/// <summary>
/// The client's select emits inconsistent labels - "Personal Loan" with a space,
/// "Business-Loan" with a hyphen, "SalaryAdvance" with neither. Normalise is what stops that
/// reaching the database as four different spellings of the same product.
/// </summary>
[TestFixture]
public class LoanTypesTests
{
    [TestCase("Business-Loan", LoanTypes.Business)]
    [TestCase("Personal Loan", LoanTypes.Personal)]
    [TestCase("Emergency-Loan", LoanTypes.Emergency)]
    [TestCase("Salary-Advance", LoanTypes.SalaryAdvance)]
    [TestCase("Business", LoanTypes.Business)]
    [TestCase("business", LoanTypes.Business)]
    [TestCase("  BUSINESS  ", LoanTypes.Business)]
    public void Normalise_maps_the_clients_labels_onto_a_known_product(string input, string expected)
    {
        Assert.That(LoanTypes.Normalise(input), Is.EqualTo(expected));
    }

    [TestCase("Mortgage")]
    [TestCase("Nonsense")]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase(null)]
    public void Normalise_returns_null_for_anything_it_does_not_recognise(string? input)
    {
        Assert.That(LoanTypes.Normalise(input), Is.Null);
    }

    [Test]
    public void Normalise_does_not_strip_Loan_from_a_product_that_is_only_that_word()
    {
        // Guards the suffix trim: stripping "Loan" from the four-letter string "Loan" would
        // leave an empty product name rather than failing to match.
        Assert.That(LoanTypes.Normalise("Loan"), Is.Null);
    }

    [Test]
    public void Every_declared_product_normalises_to_itself()
    {
        foreach (var product in LoanTypes.All)
        {
            Assert.That(LoanTypes.Normalise(product), Is.EqualTo(product), $"{product} did not round-trip");
        }
    }

    [Test]
    public void IsKnown_agrees_with_Normalise()
    {
        Assert.Multiple(() =>
        {
            Assert.That(LoanTypes.IsKnown("Business-Loan"), Is.True);
            Assert.That(LoanTypes.IsKnown("Mortgage"), Is.False);
            Assert.That(LoanTypes.IsKnown(null), Is.False);
        });
    }
}
