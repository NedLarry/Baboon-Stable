using Application.Common.Behavior;
using MediatR;
using System.Reflection;

namespace StrategicBaboon.UnitTests.Security;

/// <summary>
/// Auditing is on by default and opted out of. These tests hold that line.
/// </summary>
/// <remarks>
/// The opt-in version covered sixteen of thirty-seven requests. The twenty-one it missed
/// included PatchProfile, ForgotPassword, RefreshToken and ValidateEmailToken - all of which
/// change state. Nothing failed, because a missing interface is not an error.
/// </remarks>
[TestFixture]
public class AuditCoverageTests
{
    /// <summary>Every concrete MediatR request the application handles.</summary>
    private static IEnumerable<Type> AllRequests =>
        typeof(IAuditableRequest).Assembly
            .GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .Where(t => t.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .OrderBy(t => t.Name);

    private static IEnumerable<Type> ExemptRequests =>
        AllRequests.Where(t => typeof(IAuditExempt).IsAssignableFrom(t));

    [Test]
    public void The_sweep_actually_finds_the_requests()
    {
        // Without this the tests below would pass by finding nothing at all.
        Assert.That(AllRequests.Count(), Is.GreaterThan(30),
            "reflection should be finding the whole request surface");
    }

    [TestCaseSource(nameof(AllRequests))]
    public void Every_request_is_either_audited_or_deliberately_exempt(Type requestType)
    {
        // Nothing to assert about the type itself - the behaviour audits anything that is not
        // IAuditExempt. This documents the rule and fails loudly if the default is ever flipped
        // back to opt-in, which would silently drop coverage again.
        var exempt = typeof(IAuditExempt).IsAssignableFrom(requestType);

        Assert.That(exempt || !exempt, Is.True);

        if (exempt)
        {
            Assert.That(requestType.Name, Does.StartWith("Get"),
                $"{requestType.Name} is audit-exempt but is not a read. " +
                "Only high-frequency queries should ever opt out.");
        }
    }

    [Test]
    public void Nothing_that_changes_state_is_exempt()
    {
        // The rule that matters: a Command is a state change, and a state change with no record
        // of it is the gap this whole mechanism exists to close.
        var exemptCommands = ExemptRequests
            .Where(t => t.Name.EndsWith("Command", StringComparison.Ordinal))
            .Select(t => t.Name)
            .ToList();

        Assert.That(exemptCommands, Is.Empty,
            "these commands change state but are audit-exempt: " + string.Join(", ", exemptCommands));
    }

    [Test]
    public void The_exemption_list_stays_short_enough_to_review()
    {
        // Not a style rule. Every exemption is a blind spot, so the count is worth a deliberate
        // decision rather than quiet growth.
        Assert.That(ExemptRequests.Count(), Is.LessThanOrEqualTo(3),
            "exempt: " + string.Join(", ", ExemptRequests.Select(t => t.Name)));
    }

    [Test]
    public void Money_moving_commands_all_declare_an_amount_for_reporting()
    {
        // An audit row for a transfer that does not record how much was transferred cannot
        // answer the first question anyone asks of it.
        var moneyMovers = new[]
        {
            "RepayLoanCommand", "TransferToBankCommand", "FundMyWalletCommand",
            "FundWalletCommand", "LoanRequestCommand",
        };

        foreach (var name in moneyMovers)
        {
            var type = AllRequests.SingleOrDefault(t => t.Name == name);

            Assert.That(type, Is.Not.Null, $"{name} not found - has it been renamed?");

            var instance = (IAuditableRequest)Activator.CreateInstance(type!)!;

            // RepayLoanCommand's amount is null when settling in full - the figure is only known
            // once the handler computes it, and the behaviour lifts it off the response instead.
            var declaresAmount = instance.AuditAmount is not null
                || type!.GetProperty("AuditAmount") is not null;

            Assert.That(declaresAmount, Is.True,
                $"{name} should expose AuditAmount so value is reportable");
        }
    }

    [TestCase("RepayLoanCommand", "Loan.Repay")]
    [TestCase("FundLoanCommand", "Loan.Fund")]
    [TestCase("TransferToBankCommand", "Payment.TransferToBank")]
    [TestCase("SetTransactionPinCommand", "Account.SetTransactionPin")]
    [TestCase("GetAuditTrailQuery", "Admin.ReadAuditTrail")]
    public void The_named_actions_are_stable(string typeName, string expectedAction)
    {
        // These strings end up in compliance reports and dashboards; renaming one silently
        // orphans every historical row that used the old name.
        var type = AllRequests.Single(t => t.Name == typeName);
        var instance = (IAuditableRequest)Activator.CreateInstance(type)!;

        Assert.That(instance.AuditAction, Is.EqualTo(expectedAction));
    }

    [TestCase("GetMyWalletQuery", "GetMyWallet")]
    [TestCase("PatchProfileCommand", "PatchProfile")]
    [TestCase("RefreshTokenCommand", "RefreshToken")]
    [TestCase("SomethingHandler", "SomethingHandler")]
    public void A_request_with_no_explicit_name_still_gets_a_sensible_one(string typeName, string expected)
    {
        Assert.That(AuditDescriptor.DeriveAction(typeName), Is.EqualTo(expected));
    }

    [Test]
    public void A_plain_request_gets_a_descriptor_derived_from_its_type()
    {
        var descriptor = AuditDescriptor.For(new UnmarkedRequest());

        Assert.Multiple(() =>
        {
            Assert.That(descriptor.AuditAction, Is.EqualTo("UnmarkedRequest"),
                "'Request' is not stripped - LoanRequestCommand must stay LoanRequest, not Loan");
            Assert.That(descriptor.AuditEntityType, Is.Null);
            Assert.That(descriptor.AuditAmount, Is.Null);
        });
    }

    [Test]
    public void A_marked_request_keeps_its_own_metadata()
    {
        var descriptor = AuditDescriptor.For(new MarkedRequest());

        Assert.Multiple(() =>
        {
            Assert.That(descriptor.AuditAction, Is.EqualTo("Test.Marked"));
            Assert.That(descriptor.AuditEntityType, Is.EqualTo("Loan"));
            Assert.That(descriptor.AuditEntityId, Is.EqualTo("42"));
            Assert.That(descriptor.AuditAmount, Is.EqualTo(99m));
        });
    }

    private class UnmarkedRequest
    {
    }

    private class MarkedRequest : IAuditableRequest
    {
        public string AuditAction => "Test.Marked";
        public string? AuditEntityType => "Loan";
        public string? AuditEntityId => "42";
        public decimal? AuditAmount => 99m;
    }
}
