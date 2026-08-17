using Application.Services;
using Domain.Enums;
using MediatR;
using System.Diagnostics;

namespace Application.Common.Behavior
{
    /// <summary>
    /// Optional richer detail for an audited request.
    /// </summary>
    /// <remarks>
    /// Implementing this is no longer what turns auditing on - everything is audited by default.
    /// It exists to give a request a stable action name and to attach the entity and amount that
    /// a generic snapshot cannot infer.
    /// </remarks>
    public interface IAuditableRequest
    {
        /// <summary>Stable name for the action, e.g. <c>Loan.Repay</c>.</summary>
        string AuditAction { get; }

        /// <summary>What was acted on, where the request knows it up front.</summary>
        string? AuditEntityType => null;

        string? AuditEntityId => null;

        /// <summary>Value moved, for anything financial. Reported on directly.</summary>
        decimal? AuditAmount => null;
    }

    /// <summary>
    /// Marks a request that should NOT be audited.
    /// </summary>
    /// <remarks>
    /// For high-frequency polling reads that would bury the trail in noise without telling
    /// anyone anything. Applying this is a deliberate decision to have no record of the call, so
    /// it does not belong on anything that changes state or reads someone else's data.
    /// </remarks>
    public interface IAuditExempt
    {
    }

    /// <summary>
    /// Writes an audit row for every request that passes through MediatR - success, refusal or
    /// exception alike.
    /// </summary>
    /// <remarks>
    /// Auditing is on by default and opted out of, not the other way round. The opt-in version
    /// covered sixteen of thirty-seven requests, and the twenty-one it missed included
    /// <c>PatchProfileCommand</c>, <c>ForgotPasswordCommand</c>, <c>RefreshTokenCommand</c> and
    /// <c>ValidateEmailTokenCommand</c> - all state-changing. Inverting the default means the
    /// gap has to be created deliberately rather than by forgetting an interface.
    /// <para>
    /// Wrapping the pipeline rather than calling from inside handlers is what catches the refused
    /// paths, which are the ones an investigation actually cares about: a handler that returns
    /// early on "wrong PIN" would never reach an audit call placed at its end. This behaviour is
    /// registered outside the PIN check for the same reason.
    /// </para>
    /// </remarks>
    public class AuditBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
        where TRequest : notnull
    {
        private readonly IAuditTrailService _audit;

        public AuditBehavior(IAuditTrailService audit)
        {
            _audit = audit;
        }

        public async Task<TResponse> Handle(
            TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
        {
            if (request is IAuditExempt)
            {
                return await next();
            }

            var descriptor = AuditDescriptor.For(request);
            var stopwatch = Stopwatch.StartNew();

            try
            {
                var response = await next();

                stopwatch.Stop();

                // A BaseResponse carrying success = false is a refusal, not a success. Reading it
                // here is what keeps "denied" distinct from "worked" in the trail.
                var outcome = ResponseReader.Read(response);

                // The response fills in what the request could not know. A repayment with no
                // amount means "settle the balance", so the figure only exists once the handler
                // has worked it out - and the transaction reference is minted in there too, so
                // without this the Reference column would always be null.
                await _audit.RecordAsync(
                    descriptor.EnrichedWith(outcome.Amount, outcome.Reference),
                    outcome.Succeeded ? AuditOutcome.Success : AuditOutcome.Denied,
                    outcome.Message,
                    request,
                    (int)stopwatch.ElapsedMilliseconds,
                    cancellationToken);

                return response;
            }
            catch (TransactionPinException ex)
            {
                stopwatch.Stop();

                // The most security-relevant thing this table records.
                await _audit.RecordAsync(
                    descriptor, AuditOutcome.Denied, $"PIN check failed: {ex.Result}",
                    request, (int)stopwatch.ElapsedMilliseconds, cancellationToken);

                throw;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                await _audit.RecordAsync(
                    descriptor, AuditOutcome.Failure, ex.Message,
                    request, (int)stopwatch.ElapsedMilliseconds, cancellationToken);

                throw;
            }
        }
    }

    /// <summary>
    /// The audit metadata for a request: taken from <see cref="IAuditableRequest"/> when it
    /// implements it, derived from the type name when it does not.
    /// </summary>
    public sealed class AuditDescriptor : IAuditableRequest
    {
        private AuditDescriptor(
            string action, string? entityType, string? entityId, decimal? amount, string? reference = null)
        {
            AuditAction = action;
            AuditEntityType = entityType;
            AuditEntityId = entityId;
            AuditAmount = amount;
            AuditReference = reference;
        }

        public string AuditAction { get; }

        public string? AuditEntityType { get; }

        public string? AuditEntityId { get; }

        public decimal? AuditAmount { get; }

        /// <summary>The transaction reference, once the handler has minted one.</summary>
        public string? AuditReference { get; }

        /// <summary>
        /// Fills in amount and reference from the response, without overwriting anything the
        /// request already stated.
        /// </summary>
        public AuditDescriptor EnrichedWith(decimal? amount, string? reference) =>
            new(AuditAction, AuditEntityType, AuditEntityId, AuditAmount ?? amount, AuditReference ?? reference);

        public static AuditDescriptor For(object request) =>
            request is IAuditableRequest auditable
                ? new AuditDescriptor(
                    auditable.AuditAction, auditable.AuditEntityType, auditable.AuditEntityId, auditable.AuditAmount)
                : new AuditDescriptor(DeriveAction(request.GetType().Name), null, null, null);

        /// <summary>
        /// <c>GetMyWalletQuery</c> becomes <c>GetMyWallet</c>. Not as good as a hand-written
        /// name, but a row named after its type beats no row at all.
        /// </summary>
        public static string DeriveAction(string typeName)
        {
            foreach (var suffix in new[] { "CommandHandler", "QueryHandler", "Command", "Query" })
            {
                if (typeName.EndsWith(suffix, StringComparison.Ordinal) && typeName.Length > suffix.Length)
                {
                    return typeName[..^suffix.Length];
                }
            }

            return typeName;
        }
    }

    /// <summary>
    /// Reads success and message off a <c>BaseResponse</c> or <c>BaseResponse&lt;T&gt;</c>
    /// without the behaviour needing to know which.
    /// </summary>
    internal static class ResponseReader
    {
        /// <summary>Payload properties worth lifting onto the audit row when present.</summary>
        private static readonly string[] AmountProperties = { "AmountPaid", "Amount", "TransactAmount" };

        private static readonly string[] ReferenceProperties = { "Reference" };

        public static ResponseOutcome Read(object? response)
        {
            if (response is null)
            {
                return new ResponseOutcome(false, "No response", null, null);
            }

            var type = response.GetType();

            var success = type.GetProperty("success")?.GetValue(response) as bool?;
            var message = type.GetProperty("message")?.GetValue(response) as string;
            var data = type.GetProperty("data")?.GetValue(response);

            var amount = Read<decimal?>(data, AmountProperties);
            var reference = Read<string>(data, ReferenceProperties);

            // Not a BaseResponse at all - a query returning a bare value. Reaching the end
            // without throwing is the best signal available.
            return new ResponseOutcome(success ?? true, message, amount, reference);
        }

        private static T? Read<T>(object? data, string[] names)
        {
            if (data is null)
            {
                return default;
            }

            foreach (var name in names)
            {
                var value = data.GetType().GetProperty(name)?.GetValue(data);

                if (value is T typed)
                {
                    return typed;
                }
            }

            return default;
        }
    }

    internal readonly record struct ResponseOutcome(
        bool Succeeded, string? Message, decimal? Amount, string? Reference);
}
