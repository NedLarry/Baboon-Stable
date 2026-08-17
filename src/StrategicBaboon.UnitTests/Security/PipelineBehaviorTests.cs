using Application.Common.Behavior;
using Application.Services;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;
using MediatR;
using Microsoft.AspNetCore.Identity;
using StrategicBaboon.UnitTests.Fakes;

namespace StrategicBaboon.UnitTests.Security;

/// <summary>
/// The PIN check and the audit write are pipeline behaviours rather than code inside each
/// handler, so these tests are about the guarantee that buys: it cannot be forgotten on a new
/// command, and it cannot be skipped by a handler returning early.
/// </summary>
[TestFixture]
public class PipelineBehaviorTests
{
    private const string UserId = "user-1";
    private const string GoodPin = "4071";

    private FakeUnitOfWork _unitOfWork = null!;
    private TransactionPinService _pinService = null!;

    [SetUp]
    public void SetUp()
    {
        _unitOfWork = new FakeUnitOfWork();
        _pinService = new TransactionPinService(_unitOfWork, new PasswordHasher<ApplicationUser>());
    }

    // ---- test requests ----------------------------------------------------------------------

    private class MoveMoney : IRequest<BaseResponse>, IPinProtectedRequest, IAuditableRequest
    {
        public string? TransactionPin { get; set; }
        public decimal Amount { get; set; } = 5_000m;
        public string AuditAction => "Test.MoveMoney";
        public decimal? AuditAmount => Amount;
    }

    private class JustLook : IRequest<BaseResponse>
    {
    }

    private class NeverAudited : IRequest<BaseResponse>, IAuditExempt
    {
    }

    private static BaseResponse Ok() => new() { success = true, message = "done" };

    private static BaseResponse Refused() => new() { success = false, message = "not enough balance" };

    // ---- PIN behaviour -------------------------------------------------------------------------

    private TransactionPinBehavior<TRequest, BaseResponse> PinBehavior<TRequest>() where TRequest : notnull =>
        new(_pinService, new FakeUserContext { UserId = UserId });

    [Test]
    public async Task A_request_that_is_not_pin_protected_passes_straight_through()
    {
        var ran = false;

        await PinBehavior<JustLook>().Handle(new JustLook(), _ =>
        {
            ran = true;
            return Task.FromResult(Ok());
        }, CancellationToken.None);

        Assert.That(ran, Is.True);
    }

    [Test]
    public async Task A_correct_pin_lets_the_handler_run()
    {
        await _pinService.SetPinAsync(UserId, GoodPin);
        var ran = false;

        await PinBehavior<MoveMoney>().Handle(new MoveMoney { TransactionPin = GoodPin }, _ =>
        {
            ran = true;
            return Task.FromResult(Ok());
        }, CancellationToken.None);

        Assert.That(ran, Is.True);
    }

    [Test]
    public async Task A_wrong_pin_stops_the_handler_before_it_touches_anything()
    {
        // The whole reason this is a behaviour and not a check at the top of a handler: the
        // handler body is never entered, so it cannot half-apply something before refusing.
        await _pinService.SetPinAsync(UserId, GoodPin);
        var ran = false;

        Assert.That(
            async () => await PinBehavior<MoveMoney>().Handle(new MoveMoney { TransactionPin = "9999" }, _ =>
            {
                ran = true;
                return Task.FromResult(Ok());
            }, CancellationToken.None),
            Throws.InstanceOf<TransactionPinException>());

        Assert.That(ran, Is.False, "the handler must not have run");
    }

    [Test]
    public void A_user_with_no_pin_is_refused_with_NotSet_so_the_client_can_route_them()
    {
        Assert.That(
            async () => await PinBehavior<MoveMoney>().Handle(new MoveMoney { TransactionPin = GoodPin },
                _ => Task.FromResult(Ok()), CancellationToken.None),
            Throws.InstanceOf<TransactionPinException>()
                .With.Property(nameof(TransactionPinException.Result)).EqualTo(PinVerificationResult.NotSet));
    }

    [Test]
    public async Task A_missing_pin_on_a_protected_request_is_refused()
    {
        await _pinService.SetPinAsync(UserId, GoodPin);

        Assert.That(
            async () => await PinBehavior<MoveMoney>().Handle(new MoveMoney { TransactionPin = null },
                _ => Task.FromResult(Ok()), CancellationToken.None),
            Throws.InstanceOf<TransactionPinException>());
    }

    // ---- audit behaviour --------------------------------------------------------------------------

    private AuditBehavior<TRequest, BaseResponse> AuditBehaviorFor<TRequest>() where TRequest : notnull =>
        new(new AuditTrailService(_unitOfWork, new FakeUserContext { UserId = UserId }, new FakeRequestContext()));

    [Test]
    public async Task A_successful_command_is_audited_as_a_success()
    {
        await AuditBehaviorFor<MoveMoney>().Handle(new MoveMoney(), _ => Task.FromResult(Ok()), CancellationToken.None);

        var entry = _unitOfWork.Audits.All.Single();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Action, Is.EqualTo("Test.MoveMoney"));
            Assert.That(entry.Outcome, Is.EqualTo(AuditOutcome.Success));
            Assert.That(entry.Amount, Is.EqualTo(5_000m));
        });
    }

    [Test]
    public async Task A_handler_that_returns_success_false_is_audited_as_denied_not_success()
    {
        // Reading the envelope is what keeps a refused transfer out of the success column.
        await AuditBehaviorFor<MoveMoney>().Handle(new MoveMoney(), _ => Task.FromResult(Refused()), CancellationToken.None);

        var entry = _unitOfWork.Audits.All.Single();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Outcome, Is.EqualTo(AuditOutcome.Denied));
            Assert.That(entry.StatusMessage, Is.EqualTo("not enough balance"));
        });
    }

    [Test]
    public void A_failed_pin_attempt_is_audited_and_still_refused()
    {
        // The single most security-relevant row this table holds, and a handler-level audit call
        // would never write it - the behaviour throws before the handler is reached.
        Assert.That(
            async () => await AuditBehaviorFor<MoveMoney>().Handle(new MoveMoney(),
                new RequestHandlerDelegate<BaseResponse>(_ => throw new TransactionPinException(PinVerificationResult.Incorrect, "wrong pin")),
                CancellationToken.None),
            Throws.InstanceOf<TransactionPinException>());

        var entry = _unitOfWork.Audits.All.Single();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Outcome, Is.EqualTo(AuditOutcome.Denied));
            Assert.That(entry.StatusMessage, Does.Contain("PIN check failed"));
            Assert.That(entry.RequestSnapshot, Does.Not.Contain("4071"));
        });
    }

    [Test]
    public void An_unhandled_exception_is_audited_as_a_failure_and_rethrown()
    {
        Assert.That(
            async () => await AuditBehaviorFor<MoveMoney>().Handle(new MoveMoney(),
                new RequestHandlerDelegate<BaseResponse>(_ => throw new InvalidOperationException("database is down")),
                CancellationToken.None),
            Throws.InstanceOf<InvalidOperationException>());

        var entry = _unitOfWork.Audits.All.Single();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Outcome, Is.EqualTo(AuditOutcome.Failure), "our fault, not a refusal");
            Assert.That(entry.StatusMessage, Is.EqualTo("database is down"));
        });
    }

    [Test]
    public async Task A_request_with_no_audit_metadata_is_still_audited_under_a_derived_name()
    {
        // Auditing is on by default. This is the case the opt-in version dropped silently.
        await AuditBehaviorFor<JustLook>().Handle(new JustLook(), _ => Task.FromResult(Ok()), CancellationToken.None);

        Assert.That(_unitOfWork.Audits.All.Single().Action, Is.EqualTo("JustLook"));
    }

    [Test]
    public async Task Only_an_explicitly_exempt_request_writes_no_row()
    {
        await AuditBehaviorFor<NeverAudited>().Handle(new NeverAudited(), _ => Task.FromResult(Ok()), CancellationToken.None);

        Assert.That(_unitOfWork.Audits.All, Is.Empty);
    }
}
