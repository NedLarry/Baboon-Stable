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
/// A payment landing on a user's virtual account, reported by the provider.
/// </summary>
/// <remarks>
/// This was an ordinary open endpoint: any caller could post an account number and an amount
/// and credit any wallet on the platform. It is now a provider callback - the controller
/// verifies an HMAC signature over the raw body before this runs - and it is idempotent,
/// because providers retry and a retried credit is free money.
/// </remarks>
public class FundWalletCommand : IRequest<BaseResponse<WalletDto>>, IAuditableRequest
{
    /// <summary>The virtual account the money landed on.</summary>
    public string BankAccountNumber { get; set; }

    public decimal Amount { get; set; }

    /// <summary>
    /// The provider's own reference for this payment. Used as the idempotency key, so the same
    /// payment reported twice is credited once.
    /// </summary>
    public string? Reference { get; set; }

    public string? Narration { get; set; }

    // No transaction PIN here, deliberately. This is a machine-to-machine callback and the
    // provider has no way to know the user's PIN - the controller verifies an HMAC signature
    // over the raw body instead. The user-initiated path is FundMyWalletCommand, which does
    // require the PIN. It is still audited, because money arriving is worth a record.
    public string AuditAction => "Wallet.ProviderCredit";

    public string? AuditEntityType => "Wallet";

    public string? AuditEntityId => BankAccountNumber;

    public decimal? AuditAmount => Amount;
}

public class FundWalletCommandHandler : IRequestHandler<FundWalletCommand, BaseResponse<WalletDto>>
{
    private readonly IUnitOfworkRepository _unitOfWorkRepository;
    private readonly IWalletLedgerService _ledger;

    public FundWalletCommandHandler(IUnitOfworkRepository unitOfWorkRepository, IWalletLedgerService ledger)
    {
        _unitOfWorkRepository = unitOfWorkRepository;
        _ledger = ledger;
    }

    public async Task<BaseResponse<WalletDto>> Handle(FundWalletCommand request, CancellationToken cancellationToken)
    {
        try
        {
            if (request.Amount <= 0m)
            {
                return Failure("A funding amount must be greater than zero.");
            }

            var wallet = await _unitOfWorkRepository.WalletRepository
                .GetAllQuery()
                .Include(w => w.WalletAccount)
                .FirstOrDefaultAsync(w => w.WalletIdentifier == request.BankAccountNumber, cancellationToken);

            if (wallet == null)
            {
                Log.Warning("Funding callback for unknown account {Account}", request.BankAccountNumber);

                return Failure("Wallet not found");
            }

            var reference = string.IsNullOrWhiteSpace(request.Reference)
                ? TransactionReference.ForFunding()
                : request.Reference.Trim();

            // Providers retry on timeout. Without this the same payment credits the wallet
            // once per retry.
            var alreadyApplied = await _unitOfWorkRepository.WalletTransactionRepository
                .AnyAsync(t => t.Reference == reference);

            if (alreadyApplied)
            {
                Log.Information("Funding callback {Reference} already applied, ignoring the retry", reference);

                return new BaseResponse<WalletDto>
                {
                    success = true,
                    message = "Wallet already funded for this reference",
                    data = wallet.ToDto()
                };
            }

            await _unitOfWorkRepository.ExecuteInTransactionAsync(async () =>
            {
                await _ledger.CreditAsync(
                    wallet,
                    request.Amount,
                    WalletTransactionType.Funding,
                    reference,
                    request.Narration ?? "Wallet funding");

                return await _unitOfWorkRepository.CommitAsync();
            }, cancellationToken);

            Log.Information("Wallet {Account} funded with {Amount}, ref {Reference}",
                request.BankAccountNumber, request.Amount, reference);

            return new BaseResponse<WalletDto>
            {
                success = true,
                message = "Wallet funded successfully",
                data = wallet.ToDto()
            };
        }
        catch (DbUpdateConcurrencyException ex)
        {
            Log.Warning(ex, "Concurrent wallet update while funding {Account}", request.BankAccountNumber);

            return Failure("That wallet was being used by another payment. Please retry this callback.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error funding wallet {Account}: {@err}", request.BankAccountNumber, ex.Message);

            return Failure("An error occurred while funding the wallet");
        }
    }

    private static BaseResponse<WalletDto> Failure(string message) =>
        new() { success = false, message = message };
}
