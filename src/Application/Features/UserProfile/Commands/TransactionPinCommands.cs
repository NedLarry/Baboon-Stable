using Application.Common.Behavior;
using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using MediatR;
using Serilog;

namespace Application.Features.UserProfile.Commands
{
    /// <summary>
    /// Creates the transaction PIN. Where the client sends a user straight after registration.
    /// </summary>
    public class SetTransactionPinCommand : IRequest<BaseResponse>, IAuditableRequest
    {
        public string Pin { get; set; }

        public string ConfirmPin { get; set; }

        public string? AuditAction => "Account.SetTransactionPin";
    }

    /// <summary>
    /// Changes it. Requires the current PIN - otherwise a hijacked session is a hijacked wallet.
    /// </summary>
    public class ChangeTransactionPinCommand : IRequest<BaseResponse>, IAuditableRequest
    {
        public string CurrentPin { get; set; }

        public string NewPin { get; set; }

        public string ConfirmNewPin { get; set; }

        public string? AuditAction => "Account.ChangeTransactionPin";
    }

    /// <summary>
    /// Whether the caller has a PIN yet. The client reads this to decide whether to route to
    /// the set-up screen.
    /// </summary>
    /// <remarks>
    /// Audit-exempt: the client polls this on every screen load to decide routing, and it
    /// neither changes anything nor discloses anything. The only request currently exempt.
    /// </remarks>
    public class GetTransactionPinStatusQuery : IRequest<BaseResponse<TransactionPinStatusDto>>, IAuditExempt
    {
    }

    public class SetTransactionPinCommandHandler : IRequestHandler<SetTransactionPinCommand, BaseResponse>
    {
        private readonly ITransactionPinService _pinService;
        private readonly IUserContext _userContext;

        public SetTransactionPinCommandHandler(ITransactionPinService pinService, IUserContext userContext)
        {
            _pinService = pinService;
            _userContext = userContext;
        }

        public async Task<BaseResponse> Handle(SetTransactionPinCommand request, CancellationToken cancellationToken)
        {
            try
            {
                if (request.Pin != request.ConfirmPin)
                {
                    return new BaseResponse { success = false, message = "Those two PINs do not match." };
                }

                var (succeeded, message) = await _pinService.SetPinAsync(_userContext.UserId, request.Pin);

                return new BaseResponse { success = succeeded, message = message };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at SetTransactionPinCommandHandler");

                return new BaseResponse { success = false, message = "An error occurred while setting your PIN" };
            }
        }
    }

    public class ChangeTransactionPinCommandHandler : IRequestHandler<ChangeTransactionPinCommand, BaseResponse>
    {
        private readonly ITransactionPinService _pinService;
        private readonly IUserContext _userContext;

        public ChangeTransactionPinCommandHandler(ITransactionPinService pinService, IUserContext userContext)
        {
            _pinService = pinService;
            _userContext = userContext;
        }

        public async Task<BaseResponse> Handle(ChangeTransactionPinCommand request, CancellationToken cancellationToken)
        {
            try
            {
                if (request.NewPin != request.ConfirmNewPin)
                {
                    return new BaseResponse { success = false, message = "Those two PINs do not match." };
                }

                var (succeeded, message) = await _pinService.ChangePinAsync(
                    _userContext.UserId, request.CurrentPin, request.NewPin);

                return new BaseResponse { success = succeeded, message = message };
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error at ChangeTransactionPinCommandHandler");

                return new BaseResponse { success = false, message = "An error occurred while changing your PIN" };
            }
        }
    }

    public class GetTransactionPinStatusQueryHandler
        : IRequestHandler<GetTransactionPinStatusQuery, BaseResponse<TransactionPinStatusDto>>
    {
        private readonly ITransactionPinService _pinService;
        private readonly IUserContext _userContext;

        public GetTransactionPinStatusQueryHandler(ITransactionPinService pinService, IUserContext userContext)
        {
            _pinService = pinService;
            _userContext = userContext;
        }

        public async Task<BaseResponse<TransactionPinStatusDto>> Handle(
            GetTransactionPinStatusQuery request, CancellationToken cancellationToken)
        {
            var hasPin = await _pinService.HasPinAsync(_userContext.UserId);

            return new BaseResponse<TransactionPinStatusDto>
            {
                success = true,
                message = hasPin ? "Transaction PIN is set." : "No transaction PIN set yet.",
                data = new TransactionPinStatusDto
                {
                    HasTransactionPin = hasPin,
                    PinLength = TransactionPinService.PinLength,
                }
            };
        }
    }
}
