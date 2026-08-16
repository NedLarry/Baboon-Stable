using Application.Common.Helpers;

namespace StrategicBaboon.UnitTests.Helpers;

/// <summary>
/// References are quoted back to support and are the idempotency key for provider callbacks,
/// so uniqueness and shape both matter.
/// </summary>
[TestFixture]
public class TransactionReferenceTests
{
    [Test]
    public void A_reference_carries_its_prefix_and_todays_date()
    {
        var reference = TransactionReference.New("RPY");

        Assert.That(reference, Does.StartWith($"RPY-{DateTime.UtcNow:yyyyMMdd}-"));
    }

    [Test]
    public void A_reference_ends_in_eight_uppercase_hex_characters()
    {
        Assert.That(TransactionReference.New("RPY"), Does.Match(@"^RPY-\d{8}-[0-9A-F]{8}$"));
    }

    [Test]
    public void References_do_not_collide()
    {
        // The client used to mint its own from Date.now(), which collided for anyone paying
        // in the same second.
        var references = Enumerable.Range(0, 1000)
            .Select(_ => TransactionReference.ForRepayment())
            .ToList();

        Assert.That(references.Distinct().Count(), Is.EqualTo(references.Count));
    }

    [Test]
    public void Each_kind_of_movement_has_its_own_prefix()
    {
        Assert.Multiple(() =>
        {
            Assert.That(TransactionReference.ForRepayment(), Does.StartWith("RPY-"));
            Assert.That(TransactionReference.ForDisbursement(), Does.StartWith("DSB-"));
            Assert.That(TransactionReference.ForFunding(), Does.StartWith("FND-"));
            Assert.That(TransactionReference.ForWithdrawal(), Does.StartWith("WDR-"));
        });
    }
}
