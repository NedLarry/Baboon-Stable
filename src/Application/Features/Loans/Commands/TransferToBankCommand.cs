using Application.Common.Behavior;
using Application.Common.Helpers;
using Application.Services;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Enums;
using Domain.Repositories.interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Application.Features.Loans.Commands;

/// <summary>
/// Withdraws from the caller's wallet to a bank account.
/// </summary>
/// <remarks>
/// This sat on an unauthenticated controller and moved money out of the Nomba sub-account
/// without checking who was asking or debiting anything. It now takes the caller from their
/// token, requires the balance, and only calls the provider once the debit is recorded.
/// </remarks>
public class TransferToBankCommand : IRequest<BaseResponse<TransferResultDto>>, IPinProtectedRequest, IAuditableRequest
{
    public string accountNumber { get; set; }
    public string bankCode { get; set; }
    public decimal amount { get; set; }
    public string narration { get; set; }

    /// <summary>Confirms the account holder authorised money leaving the platform.</summary>
    public string? TransactionPin { get; set; }

    public string AuditAction => "Payment.TransferToBank";

    public string? AuditEntityType => "BankAccount";

    public string? AuditEntityId => accountNumber;

    public decimal? AuditAmount => amount;
}

public class TransferResultDto
{
    public string Reference { get; set; }

    public decimal Amount { get; set; }

    public decimal WalletBalance { get; set; }

    public NombaTransferResponse? ProviderResponse { get; set; }
}

public class TransferToBankCommandHandler : IRequestHandler<TransferToBankCommand, BaseResponse<TransferResultDto>>
{
    private readonly INombaApiService _nombaApiService;
    private readonly IUnitOfworkRepository _unitOfWork;
    private readonly IUserContext _userContext;
    private readonly IWalletLedgerService _ledger;

    public TransferToBankCommandHandler(
        INombaApiService nombaApiService,
        IUnitOfworkRepository unitOfWork,
        IUserContext userContext,
        IWalletLedgerService ledger)
    {
        _nombaApiService = nombaApiService;
        _unitOfWork = unitOfWork;
        _userContext = userContext;
        _ledger = ledger;
    }

    public async Task<BaseResponse<TransferResultDto>> Handle(TransferToBankCommand request, CancellationToken cancellationToken)
    {
        try
        {
            if (request.amount <= 0m)
            {
                return Failure("Enter an amount greater than zero.");
            }

            var wallet = await _unitOfWork.WalletRepository.GetSingleAsync(w => w.UserId == _userContext.UserId);
            if (wallet is null)
            {
                return Failure("Your wallet is not ready yet.");
            }

            if (wallet.Balance < request.amount)
            {
                return Failure($"Your wallet balance of {wallet.Balance:N2} does not cover {request.amount:N2}.");
            }

            // Only a bank account the caller has already saved can be withdrawn to. Otherwise
            // this endpoint is a way to move a compromised account's balance anywhere at all.
            var isOwnBank = await _unitOfWork.BankRepository.AnyAsync(b =>
                b.UserId == _userContext.UserId && b.AccountNumber == request.accountNumber);

            if (!isOwnBank)
            {
                return Failure("Add this bank account to your profile before withdrawing to it.");
            }

            var reference = TransactionReference.ForWithdrawal();

            // The debit is committed before the provider is called: a transfer that succeeds
            // upstream while the debit is still uncommitted is money out with the balance intact.
            // A provider failure then refunds, which is recoverable - the reverse is not.
            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                wallet.Balance -= request.amount;
                wallet.ModifiedAt = DateTime.UtcNow;

                await _unitOfWork.WalletRepository.UpdateAsync(wallet);

                await _unitOfWork.WalletTransactionRepository.InsertAsync(new Domain.Persistence.Entities.WalletTransaction
                {
                    TransactAmount = request.amount,
                    FromUserId = _userContext.UserId,
                    ToUserId = _userContext.UserId,
                    Type = WalletTransactionType.Withdrawal,
                    Reference = reference,
                    Narration = request.narration ?? $"Withdrawal to {request.accountNumber}",
                    CreatedAt = DateTime.UtcNow,
                    ModifiedAt = DateTime.UtcNow,
                });

                return await _unitOfWork.CommitAsync();
            }, cancellationToken);

            var transferResponse = await _nombaApiService.TransferFromSubAccount(
                request.accountNumber, request.bankCode, request.amount, request.narration);

            if (transferResponse is null)
            {
                await RefundAsync(wallet, request.amount, reference, cancellationToken);

                return Failure("The transfer could not be completed. Your wallet has not been debited.");
            }

            Log.Information("Withdrawal {Reference} of {Amount} to {Account} for {Email}",
                reference, request.amount, request.accountNumber, _userContext.Email);

            return new BaseResponse<TransferResultDto>
            {
                success = true,
                message = "Transfer to bank initiated successfully.",
                data = new TransferResultDto
                {
                    Reference = reference,
                    Amount = request.amount,
                    WalletBalance = wallet.Balance,
                    ProviderResponse = transferResponse,
                }
            };
        }
        catch (DbUpdateConcurrencyException ex)
        {
            Log.Warning(ex, "Concurrent wallet update while withdrawing for {Email}", _userContext.Email);

            return Failure("That wallet was being used by another payment. Please try again.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error transferring to bank: {@err}", ex.Message);

            return Failure("An error occurred while processing your transfer");
        }
    }

    /// <summary>
    /// Puts the money back when the provider refused it, and leaves an audit row rather than
    /// quietly rewinding the balance.
    /// </summary>
    private async Task RefundAsync(
        Domain.Persistence.Entities.Wallet wallet, decimal amount, string originalReference, CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                await _ledger.CreditAsync(
                    wallet,
                    amount,
                    WalletTransactionType.Funding,
                    TransactionReference.New("RVS"),
                    $"Reversal of failed withdrawal {originalReference}");

                return await _unitOfWork.CommitAsync();
            }, cancellationToken);

            Log.Information("Reversed failed withdrawal {Reference} of {Amount}", originalReference, amount);
        }
        catch (Exception ex)
        {
            // The debit stands and the money never left. Loud, because it needs a human.
            Log.Error(ex, "COULD NOT REVERSE withdrawal {Reference} of {Amount} for wallet {Wallet}. " +
                          "The user has been debited without a transfer.", originalReference, amount, wallet.WalletIdentifier);
        }
    }

    private static BaseResponse<TransferResultDto> Failure(string message) =>
        new() { success = false, message = message };
}
