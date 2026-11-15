using System.Reflection;
using Application.Common.Behavior;
using Application.Features.Loans.Commands;
using Microsoft.AspNetCore.Authorization;
using StrategicBaboon.Controllers;

namespace StrategicBaboon.UnitTests.Instantly;

[TestFixture]
public class InstantlyEndpointRulesTests
{
    [Test]
    public void The_Instantly_webhook_is_anonymous_like_the_Nomba_one()
    {
        var action = typeof(PaymentsController).GetMethod(nameof(PaymentsController.InstantlyWebhook))!;

        Assert.That(action.GetCustomAttribute<AllowAnonymousAttribute>(), Is.Not.Null,
            "a provider cannot present a bearer token; it is signature-verified instead");
    }

    // Reported on by name; renaming it would orphan every historical reversal row.
    [Test]
    public void Withdrawal_reversals_are_audited_under_a_stable_name()
    {
        IAuditableRequest command = new ReverseWithdrawalCommand { Reference = "WDR-1", Amount = 10m };

        Assert.That(command.AuditAction, Is.EqualTo("Payment.ReverseWithdrawal"));
        Assert.That(command.AuditAmount, Is.EqualTo(10m));
    }
}
