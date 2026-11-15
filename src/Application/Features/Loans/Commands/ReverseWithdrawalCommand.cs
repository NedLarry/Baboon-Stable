using Application.Common.Behavior;
using Application.Common.Helpers;
using Application.Common.Mapping;
using Application.Services;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Loans.Commands;

/// <summary>
/// The provider reporting that a withdrawal it had accepted did not reach the bank: the money
/// never left, so it goes back to the wallet.
/// </summary>
/// <remarks>
/// Machine-to-machine, like <see cref="FundWalletCommand"/>: the controller has verified the
/// provider's signature before this runs, and there is no user or PIN. Idempotent - providers
/// retry, and the immediate-refusal path in <see cref="TransferToBankCommand"/> uses the same
/// reversal - see <see cref="WithdrawalReversal"/>.
/// </remarks>
public class ReverseWithdrawalCommand : IRequest<BaseResponse<WalletDto>>, IAuditableRequest
{
    /// <summary>The withdrawal's own reference (WDR-…), which the provider echoes back.</summary>
    public string Reference { get; set; } = string.Empty;

    public string? Reason { get; set; }

    /// <summary>What the provider says the failed transfer was for, in naira.</summary>
    public decimal? Amount { get; set; }

    public string AuditAction => "Payment.ReverseWithdrawal";

    public string? AuditEntityType => "WalletTransaction";

    public string? AuditEntityId => Reference;

    public decimal? AuditAmount => Amount;
}

public class ReverseWithdrawalCommandHandler : IRequestHandler<ReverseWithdrawalCommand, BaseResponse<WalletDto>>
{
    /// <summary>A message the controller treats as permanent: retrying will not make the withdrawal exist.</summary>
    public const string UnknownWithdrawal = "Unknown withdrawal";

    private readonly IUnitOfworkRepository _unitOfWork;
    private readonly IWalletLedgerService _ledger;

    public ReverseWithdrawalCommandHandler(IUnitOfworkRepository unitOfWork, IWalletLedgerService ledger)
    {
        _unitOfWork = unitOfWork;
        _ledger = ledger;
    }

    public async Task<BaseResponse<WalletDto>> Handle(ReverseWithdrawalCommand request, CancellationToken cancellationToken)
    {
        try
        {
            var withdrawal = await _unitOfWork.WalletTransactionRepository.GetSingleAsync(t =>
                t.Reference == request.Reference && t.Type == WalletTransactionType.Withdrawal);

            if (withdrawal is null)
            {
                Log.Warning("Provider reported failure for unknown withdrawal {Reference}", request.Reference);
                return Failure(UnknownWithdrawal);
            }

            // The provider's figure must describe this withdrawal; anything else is not a
            // reversal of it, whatever the signature says.
            if (request.Amount is { } reported && reported != withdrawal.TransactAmount)
            {
                Log.Error("Withdrawal {Reference} is {Amount} but the provider reported a failure for {Reported} - not reversed, needs review",
                    request.Reference, withdrawal.TransactAmount, reported);
                return Failure(UnknownWithdrawal);
            }

            var wallet = await _unitOfWork.WalletRepository.GetSingleAsync(w => w.UserId == withdrawal.FromUserId);
            if (wallet is null)
            {
                Log.Error("Withdrawal {Reference} has no wallet to reverse into", request.Reference);
                return Failure(UnknownWithdrawal);
            }

            var reversed = await WithdrawalReversal.ReverseAsync(
                _unitOfWork, _ledger, wallet, withdrawal.TransactAmount, request.Reference,
                request.Reason ?? "the bank rejected the transfer", cancellationToken);

            return new BaseResponse<WalletDto>
            {
                success = true,
                message = reversed ? "Withdrawal reversed" : "Withdrawal already reversed",
                data = wallet.ToDto()
            };
        }
        catch (DbUpdateConcurrencyException ex)
        {
            Log.Warning(ex, "Concurrent wallet update while reversing {Reference}", request.Reference);
            return Failure("That wallet was being used by another payment. Please retry this callback.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error reversing withdrawal {Reference}", request.Reference);
            return Failure("An error occurred while reversing the withdrawal");
        }
    }

    private static BaseResponse<WalletDto> Failure(string message) => new() { success = false, message = message };
}
