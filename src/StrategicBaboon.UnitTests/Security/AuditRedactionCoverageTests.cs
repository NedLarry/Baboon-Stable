using Application.Common.Behavior;
using Application.Services;
using Domain.Enums;
using StrategicBaboon.UnitTests.Fakes;
using System.Reflection;

namespace StrategicBaboon.UnitTests.Security;

/// <summary>
/// Sweeps every real auditable command rather than a hand-written sample.
/// </summary>
/// <remarks>
/// Written after the hand-written sample missed one. The redaction list covered <c>Pin</c>,
/// <c>CurrentPin</c> and <c>NewPin</c> but not <c>ConfirmPin</c>, so setting a PIN wrote it into
/// the audit table in clear text - and every existing test passed, because none of them used the
/// real command. Reflecting over the assembly is what makes the next command with a secret field
/// fail here instead of in production.
/// </remarks>
[TestFixture]
public class AuditRedactionCoverageTests
{
    /// <summary>Every concrete request in the Application assembly that gets audited.</summary>
    private static IEnumerable<Type> AuditableCommands =>
        typeof(IAuditableRequest).Assembly
            .GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IAuditableRequest).IsAssignableFrom(t))
            .OrderBy(t => t.Name);

    [Test]
    public void There_are_auditable_commands_to_check()
    {
        // Guards the sweep itself: if the reflection stops finding anything, the tests below
        // would pass vacuously.
        Assert.That(AuditableCommands.Count(), Is.GreaterThan(5));
    }

    [TestCaseSource(nameof(AuditableCommands))]
    public void No_secret_bearing_property_escapes_redaction(Type commandType)
    {
        var suspicious = commandType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => LooksLikeASecret(p.Name))
            .Where(p => !AuditTrailService.IsSecret(p.Name))
            .Select(p => p.Name)
            .ToList();

        Assert.That(suspicious, Is.Empty,
            $"{commandType.Name} has properties that look secret-bearing but are not redacted: " +
            string.Join(", ", suspicious));
    }

    /// <summary>
    /// Deliberately broader than the service's own rule, so this test can catch a name the
    /// service would let through rather than merely restating it.
    /// </summary>
    private static bool LooksLikeASecret(string name)
    {
        string[] stems = { "pin", "password", "passcode", "token", "secret", "otp", "credential", "bvn", "nin" };

        return stems.Any(stem => name.Contains(stem, StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task Setting_a_pin_does_not_write_it_to_the_audit_table()
    {
        // The exact case that leaked. Uses the real command, with a real PIN in both fields.
        var unitOfWork = new FakeUnitOfWork();
        var service = new AuditTrailService(unitOfWork, new FakeUserContext(), new FakeRequestContext());

        var command = new Application.Features.UserProfile.Commands.SetTransactionPinCommand
        {
            Pin = "4071",
            ConfirmPin = "4071",
        };

        await service.RecordAsync(command, AuditOutcome.Success, "Transaction PIN created.", command, 5);

        var snapshot = unitOfWork.Audits.All.Single().RequestSnapshot;

        Assert.Multiple(() =>
        {
            Assert.That(snapshot, Does.Not.Contain("4071"));
            Assert.That(snapshot, Does.Contain("ConfirmPin"));
            Assert.That(snapshot, Does.Contain("[redacted]"));
        });
    }

    [Test]
    public async Task Changing_a_pin_does_not_write_either_pin_to_the_audit_table()
    {
        var unitOfWork = new FakeUnitOfWork();
        var service = new AuditTrailService(unitOfWork, new FakeUserContext(), new FakeRequestContext());

        var command = new Application.Features.UserProfile.Commands.ChangeTransactionPinCommand
        {
            CurrentPin = "4071",
            NewPin = "8256",
            ConfirmNewPin = "8256",
        };

        await service.RecordAsync(command, AuditOutcome.Success, "Transaction PIN changed.", command, 5);

        var snapshot = unitOfWork.Audits.All.Single().RequestSnapshot;

        Assert.Multiple(() =>
        {
            Assert.That(snapshot, Does.Not.Contain("4071"));
            Assert.That(snapshot, Does.Not.Contain("8256"));
        });
    }

    [Test]
    public async Task Resetting_a_password_does_not_write_the_password_or_token()
    {
        var unitOfWork = new FakeUnitOfWork();
        var service = new AuditTrailService(unitOfWork, new FakeUserContext(), new FakeRequestContext());

        var command = new Application.Features.Onboarding.Command.ResetPasswordCommand
        {
            Email = "chidi@baboon.test",
            NewPassword = "Sup3rSecret!",
            ConfirmPassword = "Sup3rSecret!",
            Token = "CfDJ8Ka+Qd1n",
        };

        await service.RecordAsync(command, AuditOutcome.Success, "Password reset successful.", command, 5);

        var snapshot = unitOfWork.Audits.All.Single().RequestSnapshot;

        Assert.Multiple(() =>
        {
            Assert.That(snapshot, Does.Not.Contain("Sup3rSecret!"));
            Assert.That(snapshot, Does.Not.Contain("CfDJ8Ka"));
            // The email is not a secret and is the useful part of the row.
            Assert.That(snapshot, Does.Contain("chidi@baboon.test"));
        });
    }
}
