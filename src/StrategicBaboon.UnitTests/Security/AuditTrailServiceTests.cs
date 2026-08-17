using Application.Common.Behavior;
using Application.Services;
using Domain.Enums;
using Domain.Persistence.Entities;
using StrategicBaboon.UnitTests.Fakes;

namespace StrategicBaboon.UnitTests.Security;

/// <summary>
/// The audit table is the one most likely to be handed to an auditor, so the tests that matter
/// most here are about what must never reach it.
/// </summary>
[TestFixture]
public class AuditTrailServiceTests
{
    private FakeUnitOfWork _unitOfWork = null!;
    private AuditTrailService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _unitOfWork = new FakeUnitOfWork();
        _service = new AuditTrailService(_unitOfWork, new FakeUserContext(), new FakeRequestContext());
    }

    /// <summary>A realistic money-moving request, secrets and all.</summary>
    private class RepayPayload : IAuditableRequest
    {
        public long LoanId { get; set; } = 42;
        public decimal Amount { get; set; } = 50_000m;
        public string? TransactionPin { get; set; } = "4071";
        public string? Password { get; set; } = "Password123";
        public string? Token { get; set; } = "CfDJ8Ka+Qd1n";
        public string? BVN { get; set; } = "22334455667";
        public string? Narration { get; set; } = "Loan repayment";

        public string AuditAction => "Loan.Repay";
        public string? AuditEntityType => "LoanRequest";
        public string? AuditEntityId => LoanId.ToString();
        public decimal? AuditAmount => Amount;
    }

    private async Task<AuditTrail> RecordAsync(
        AuditOutcome outcome = AuditOutcome.Success, string? message = "Repayment received.")
    {
        var payload = new RepayPayload();

        await _service.RecordAsync(payload, outcome, message, payload, 123);

        return _unitOfWork.Audits.All.Single();
    }

    // ---- redaction ---------------------------------------------------------------------------

    [TestCase("4071", Description = "the transaction PIN")]
    [TestCase("Password123", Description = "the password")]
    [TestCase("CfDJ8Ka+Qd1n", Description = "the token")]
    [TestCase("22334455667", Description = "the BVN")]
    public async Task No_secret_from_the_request_reaches_the_audit_row(string secret)
    {
        var entry = await RecordAsync();

        Assert.That(entry.RequestSnapshot, Does.Not.Contain(secret));
    }

    [Test]
    public async Task Redacted_fields_are_marked_rather_than_dropped()
    {
        // Keeping the key with a placeholder is what tells a reviewer a PIN was supplied at all,
        // which is itself worth knowing.
        var entry = await RecordAsync();

        Assert.Multiple(() =>
        {
            Assert.That(entry.RequestSnapshot, Does.Contain("TransactionPin"));
            Assert.That(entry.RequestSnapshot, Does.Contain("[redacted]"));
        });
    }

    [Test]
    public async Task The_non_secret_detail_is_kept()
    {
        var entry = await RecordAsync();

        Assert.Multiple(() =>
        {
            Assert.That(entry.RequestSnapshot, Does.Contain("Loan repayment"));
            Assert.That(entry.RequestSnapshot, Does.Contain("42"));
        });
    }

    // ---- the compliance fields ----------------------------------------------------------------

    [Test]
    public async Task The_row_records_who_did_what_from_where()
    {
        var entry = await RecordAsync();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Action, Is.EqualTo("Loan.Repay"));
            Assert.That(entry.Outcome, Is.EqualTo(AuditOutcome.Success));
            Assert.That(entry.UserId, Is.EqualTo("user-1"));
            Assert.That(entry.UserEmail, Is.EqualTo("chidi@baboon.test"));
            Assert.That(entry.UserRoles, Is.EqualTo("Loanee"));
            Assert.That(entry.IpAddress, Is.EqualTo("102.89.1.7"));
            Assert.That(entry.UserAgent, Does.Contain("Mozilla"));
            Assert.That(entry.HttpMethod, Is.EqualTo("POST"));
            Assert.That(entry.Path, Is.EqualTo("/api/Loan/42/repay"));
            Assert.That(entry.CorrelationId, Is.EqualTo("trace-abc"));
            Assert.That(entry.EntityType, Is.EqualTo("LoanRequest"));
            Assert.That(entry.EntityId, Is.EqualTo("42"));
            Assert.That(entry.Amount, Is.EqualTo(50_000m));
            Assert.That(entry.DurationMs, Is.EqualTo(123));
            Assert.That(entry.CreatedAt, Is.Not.EqualTo(default(DateTime)));
        });
    }

    [TestCase(AuditOutcome.Success)]
    [TestCase(AuditOutcome.Denied)]
    [TestCase(AuditOutcome.Failure)]
    public async Task Every_outcome_is_recorded_not_just_the_happy_one(AuditOutcome outcome)
    {
        // A trail that only holds successes is useless for an investigation - the refusals are
        // the interesting rows.
        var entry = await RecordAsync(outcome, "whatever happened");

        Assert.That(entry.Outcome, Is.EqualTo(outcome));
    }

    // ---- resilience -----------------------------------------------------------------------------

    [Test]
    public void A_failed_audit_write_never_propagates_to_the_caller()
    {
        // Refusing a user's loan because a logging table was full would be worse than the gap.
        // The failure is logged loudly instead.
        _unitOfWork.Audits.ThrowOnWrite = new InvalidOperationException("audit table is full");

        var payload = new RepayPayload();

        Assert.That(
            async () => await _service.RecordAsync(payload, AuditOutcome.Success, "ok", payload, 1),
            Throws.Nothing);
    }

    [Test]
    public async Task An_overlong_status_message_is_truncated_rather_than_rejected()
    {
        var payload = new RepayPayload();

        await _service.RecordAsync(payload, AuditOutcome.Failure, new string('x', 5000), payload, 1);

        Assert.That(_unitOfWork.Audits.All.Single().StatusMessage!.Length, Is.EqualTo(1000));
    }

    [Test]
    public async Task Events_outside_the_mediatr_pipeline_can_be_recorded_too()
    {
        await _service.RecordAsync("Account.VerifyEmail", AuditOutcome.Success, "Confirmed",
            entityType: "ApplicationUser", entityId: "user-1");

        var entry = _unitOfWork.Audits.All.Single();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Action, Is.EqualTo("Account.VerifyEmail"));
            Assert.That(entry.RequestSnapshot, Is.Null, "there is no request body to snapshot");
        });
    }
}
