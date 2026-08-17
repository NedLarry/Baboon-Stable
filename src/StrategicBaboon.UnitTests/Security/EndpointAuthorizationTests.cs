using Domain.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using System.Reflection;

namespace StrategicBaboon.UnitTests.Security;

/// <summary>
/// Reads the authorization attributes off every controller action and asserts the role matrix.
/// </summary>
/// <remarks>
/// LoanController and PaymentsController were both a bare <c>[Authorize]</c>, which lets any
/// authenticated caller through - so a Loaner could open a loan, a Loanee could fund one, and an
/// Admin could do both. Attributes are easy to drop in a refactor and nothing else notices, so
/// the matrix is asserted here rather than trusted.
/// </remarks>
[TestFixture]
public class EndpointAuthorizationTests
{
    private static Assembly Api => typeof(Program).Assembly;

    private static IEnumerable<Type> Controllers =>
        Api.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .OrderBy(t => t.Name);

    private static Type Controller(string name) => Controllers.Single(t => t.Name == name);

    private static MethodInfo Action(string controller, string method) =>
        Controller(controller).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Single(m => m.Name == method);

    /// <summary>Roles that can reach an action, taking the class-level filter into account.</summary>
    private static string[] AllowedRoles(string controller, string method)
    {
        var action = Action(controller, method);

        if (action.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
        {
            return new[] { "*anonymous*" };
        }

        var onAction = action.GetCustomAttribute<AuthorizeAttribute>();
        var onClass = Controller(controller).GetCustomAttribute<AuthorizeAttribute>();

        // An action-level Roles filter narrows the class-level one; both must be satisfied.
        var roles = onAction?.Roles ?? onClass?.Roles;

        return string.IsNullOrWhiteSpace(roles)
            ? Array.Empty<string>()
            : roles.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    // ---- the two controllers that move money must never be open to all authenticated ----

    [TestCase("LoanController")]
    [TestCase("PaymentsController")]
    [TestCase("AdminController")]
    public void The_sensitive_controllers_name_their_roles(string controller)
    {
        var authorize = Controller(controller).GetCustomAttribute<AuthorizeAttribute>();

        Assert.That(authorize, Is.Not.Null, $"{controller} has no [Authorize] at all");
        Assert.That(authorize!.Roles, Is.Not.Null.And.Not.Empty,
            $"{controller} uses a bare [Authorize], which admits every authenticated caller including Admin");
    }

    [Test]
    public void Admin_cannot_reach_the_loan_or_payment_controllers()
    {
        foreach (var controller in new[] { "LoanController", "PaymentsController" })
        {
            var roles = Controller(controller).GetCustomAttribute<AuthorizeAttribute>()!.Roles!;

            Assert.That(roles, Does.Not.Contain(Roles.Admin),
                $"{controller} admits Admin - an administrator who can approve loans can approve their own");
        }
    }

    [Test]
    public void Only_admin_can_reach_the_admin_controller()
    {
        Assert.That(Controller("AdminController").GetCustomAttribute<AuthorizeAttribute>()!.Roles,
            Is.EqualTo(Roles.Admin));
    }

    // ---- borrowing is Loanee-only -------------------------------------------------------

    [TestCase("LoanRequest", Description = "opening a request")]
    [TestCase("Eligibility")]
    [TestCase("RepayLoan")]
    [TestCase("MyLoans")]
    [TestCase("DueLoans")]
    [TestCase("History")]
    public void Borrowing_actions_admit_only_a_Loanee(string action)
    {
        var roles = AllowedRoles("LoanController", action);

        Assert.That(roles, Is.EqualTo(new[] { Roles.Loanee }),
            $"{action} should be Loanee-only - a Loaner cannot request or repay a loan");
    }

    // ---- lending is Loaner-only ---------------------------------------------------------

    [TestCase("FundLoan", Description = "approve and fund in one")]
    [TestCase("FundedLoans")]
    public void Lending_actions_admit_only_a_Loaner(string action)
    {
        var roles = AllowedRoles("LoanController", action);

        Assert.That(roles, Is.EqualTo(new[] { Roles.Loaner }),
            $"{action} should be Loaner-only - a Loanee cannot approve or fund a loan");
    }

    [Test]
    public void The_removed_approve_and_disburse_pair_is_really_gone()
    {
        // FundLoan replaced both. A stray disburse endpoint with the old, un-debited behaviour
        // would be a way straight past the new one.
        var methods = Controller("LoanController")
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .ToArray();

        Assert.That(methods, Does.Not.Contain("ApproveLoan"));
        Assert.That(methods, Does.Not.Contain("DisburseLoan"));
    }

    // ---- shared reads --------------------------------------------------------------------

    [TestCase("LoanRequestList", Description = "the open market")]
    [TestCase("LoanById")]
    public void Shared_loan_reads_admit_both_transacting_roles_but_not_admin(string action)
    {
        var roles = AllowedRoles("LoanController", action);

        Assert.Multiple(() =>
        {
            Assert.That(roles, Does.Contain(Roles.Loaner));
            Assert.That(roles, Does.Contain(Roles.Loanee));
            Assert.That(roles, Does.Not.Contain(Roles.Admin));
        });
    }

    // ---- accounts: admins log in, but hold no wallet or PIN ------------------------------

    [TestCase("UserDashboard")]
    [TestCase("TransactionPinStatus")]
    [TestCase("SetTransactionPin")]
    [TestCase("ChangeTransactionPin")]
    [TestCase("Transactions")]
    public void Wallet_and_pin_actions_exclude_admin(string action)
    {
        var roles = AllowedRoles("AccountsController", action);

        Assert.That(roles, Does.Not.Contain(Roles.Admin),
            $"{action} should not be reachable by an Admin - they have no wallet");
        Assert.That(roles, Is.Not.Empty, $"{action} must name its roles");
    }

    [TestCase("LoginUser")]
    public void Login_stays_anonymous(string action)
    {
        Assert.That(AllowedRoles("AccountsController", action), Is.EqualTo(new[] { "*anonymous*" }));
    }

    [Test]
    public void An_admin_can_still_log_out_and_read_their_own_profile()
    {
        // They are seeded complete and only ever log in, but locking them out of their own
        // profile and session would be gratuitous.
        foreach (var action in new[] { "Logout", "Profile" })
        {
            Assert.That(AllowedRoles("AccountsController", action), Is.Empty,
                $"{action} should be any authenticated user, not role-restricted");
        }
    }

    // ---- the webhook is the one deliberate anonymous money path ---------------------------

    [Test]
    public void The_provider_webhook_is_anonymous_but_the_rest_of_payments_is_not()
    {
        Assert.That(AllowedRoles("PaymentsController", "NombaWebhook"), Is.EqualTo(new[] { "*anonymous*" }),
            "a provider cannot present a bearer token; it is signature-verified instead");

        foreach (var action in new[] { "Wallet", "TransferToBank", "FundWallet" })
        {
            var roles = AllowedRoles("PaymentsController", action);

            Assert.That(roles, Does.Contain(Roles.Loaner));
            Assert.That(roles, Does.Contain(Roles.Loanee));
            Assert.That(roles, Does.Not.Contain(Roles.Admin));
        }
    }

    [Test]
    public void No_controller_action_is_left_completely_unprotected_by_accident()
    {
        // Onboarding is deliberately public (register, login, verify, reset). Everything else
        // must either authorize or say out loud that it is anonymous.
        var unguarded = new List<string>();

        foreach (var controller in Controllers.Where(c => c.Name != "OnboardingController"))
        {
            if (controller.GetCustomAttribute<AuthorizeAttribute>() is not null)
            {
                continue;
            }

            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                         .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any()))
            {
                if (action.GetCustomAttribute<AuthorizeAttribute>() is null &&
                    action.GetCustomAttribute<AllowAnonymousAttribute>() is null)
                {
                    unguarded.Add($"{controller.Name}.{action.Name}");
                }
            }
        }

        Assert.That(unguarded, Is.Empty, "unprotected: " + string.Join(", ", unguarded));
    }
}
