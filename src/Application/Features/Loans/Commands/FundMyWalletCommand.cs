using Application.Common.Behavior;
using Application.Common.Helpers;
using Application.Common.Mapping;
using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Loans.Commands
{
    /// <summary>
    /// Credits the caller's own wallet, confirmed with their transaction PIN.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="FundWalletCommand"/>, which is the provider callback. That one
    /// cannot carry a PIN - Nomba does not have the user's - so it is authenticated by an HMAC
    /// signature over the raw body instead. This is the user-initiated path, and it is the one
    /// the PIN belongs on.
    /// <para>
    /// It only ever credits the caller's own wallet: the account number is resolved from their
    /// identity rather than taken from the request, so there is no wallet to point it at but
    /// their own.
    /// </para>
    /// </remarks>
    public class FundMyWalletCommand : IRequest<BaseResponse<WalletDto>>, IPinProtectedRequest, IAuditableRequest
    {
        public decimal Amount { get; set; }

        public string? Narration { get; set; }

        public string? TransactionPin { get; set; }

        public string AuditAction => "Wallet.Fund";

        public string? AuditEntityType => "Wallet";

        public decimal? AuditAmount => Amount;
    }

    public class FundMyWalletCommandHandler : IRequestHandler<FundMyWalletCommand, BaseResponse<WalletDto>>
    {
        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IWalletLedgerService _ledger;
        private readonly IUserContext _userContext;

        public FundMyWalletCommandHandler(
            IUnitOfworkRepository unitOfWork,
            IWalletLedgerService ledger,
            IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _ledger = ledger;
            _userContext = userContext;
        }

        public async Task<BaseResponse<WalletDto>> Handle(FundMyWalletCommand request, CancellationToken cancellationToken)
        {
            try
            {
                if (request.Amount <= 0m)
                {
                    return Failure("Enter an amount greater than zero.");
                }

                var wallet = await _unitOfWork.WalletRepository
                    .GetAllQuery()
                    .Include(w => w.WalletAccount)
                    .FirstOrDefaultAsync(w => w.UserId == _userContext.UserId, cancellationToken);

                if (wallet is null)
                {
                    return Failure("Your wallet is not ready yet.");
                }

                var reference = TransactionReference.ForFunding();

                await _unitOfWork.ExecuteInTransactionAsync(async () =>
                {
                    await _ledger.CreditAsync(
                        wallet,
                        request.Amount,
                        WalletTransactionType.Funding,
                        reference,
                        request.Narration ?? "Wallet funding");

                    return await _unitOfWork.CommitAsync();
                }, cancellationToken);

                Log.Information("Wallet funded with {Amount} for {Email}, ref {Reference}",
                    request.Amount, _userContext.Email, reference);

                return new BaseResponse<WalletDto>
                {
                    success = true,
                    message = "Wallet funded successfully",
                    data = wallet.ToDto()
                };
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Log.Warning(ex, "Concurrent wallet update while funding for {Email}", _userContext.Email);

                return Failure("That wallet was being used by another payment. Please try again.");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error funding wallet for {Email}: {@err}", _userContext.Email, ex.Message);

                return Failure("An error occurred while funding your wallet");
            }
        }

        private static BaseResponse<WalletDto> Failure(string message) =>
            new() { success = false, message = message };
    }
}
