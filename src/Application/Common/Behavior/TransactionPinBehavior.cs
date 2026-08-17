using Application.Services;
using Application.Services.interfaces;
using MediatR;
using Serilog;

namespace Application.Common.Behavior
{
    /// <summary>
    /// Marks a request that moves money and therefore has to carry the user's transaction PIN.
    /// </summary>
    public interface IPinProtectedRequest
    {
        string? TransactionPin { get; }
    }

    /// <summary>
    /// Raised when a PIN is missing, wrong, or locked out. Mapped to 403 by the exception
    /// middleware.
    /// </summary>
    public class TransactionPinException : Exception
    {
        public TransactionPinException(PinVerificationResult result, string message) : base(message)
        {
            Result = result;
        }

        public PinVerificationResult Result { get; }
    }

    /// <summary>
    /// Verifies the transaction PIN before any money-moving handler runs.
    /// </summary>
    /// <remarks>
    /// A pipeline behaviour rather than a check inside each handler. Six commands need this, and
    /// the failure mode of the copy-paste version is that the seventh one silently does not -
    /// which is not a bug anyone notices until money has moved. Here, implementing
    /// <see cref="IPinProtectedRequest"/> is the whole of the opt-in, and the check cannot be
    /// forgotten or reordered after a balance has already been touched.
    /// </remarks>
    public class TransactionPinBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
        where TRequest : notnull
    {
        private readonly ITransactionPinService _pinService;
        private readonly IUserContext _userContext;

        public TransactionPinBehavior(ITransactionPinService pinService, IUserContext userContext)
        {
            _pinService = pinService;
            _userContext = userContext;
        }

        public async Task<TResponse> Handle(
            TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
        {
            if (request is not IPinProtectedRequest pinProtected)
            {
                return await next();
            }

            var userId = _userContext.UserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                throw new TransactionPinException(
                    PinVerificationResult.NotSet, "You must be signed in to authorise this.");
            }

            var (result, message) = await _pinService.VerifyAsync(userId, pinProtected.TransactionPin);

            if (result != PinVerificationResult.Ok)
            {
                // The PIN itself is never logged, only the outcome.
                Log.Warning("PIN check {Result} for {UserId} on {Request}",
                    result, userId, typeof(TRequest).Name);

                throw new TransactionPinException(result, message);
            }

            return await next();
        }
    }
}
