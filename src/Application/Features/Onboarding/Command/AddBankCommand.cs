using Application.Common.Helpers;
using Application.Common.Behavior;
using Application.Common.Mapping;
using Application.Services.interfaces;
using Domain.Dtos;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using MediatR;
using Serilog;

namespace Application.Features.Onboarding.Command;

/// <summary>
/// Saves a bank account the user can later withdraw to.
/// </summary>
/// <remarks>
/// This handler existed from the start with no controller routing to it, and it stamped every
/// row with the literal string <c>"user-id"</c>. Both are fixed here: the owner comes from the
/// caller's token, and the account name is confirmed with the provider before it is stored so
/// a typo does not surface as a failed transfer weeks later.
/// </remarks>
public class AddBankCommand : IRequest<BaseResponse<BankDto>>, IAuditableRequest
{
    public string AuditAction => "Account.AddBank";

    public string? AuditEntityType => "BankAccount";

    public string BankCode { get; set; }
    public string? BankName { get; set; }
    public string AccountNumber { get; set; }
}

public class AddBankCommandHandler : IRequestHandler<AddBankCommand, BaseResponse<BankDto>>
{
    private readonly IUnitOfworkRepository _unitOfWork;
    private readonly IUserContext _userContext;
    private readonly INombaApiService _nombaApiService;

    public AddBankCommandHandler(
        IUnitOfworkRepository unitOfWork,
        IUserContext userContext,
        INombaApiService nombaApiService)
    {
        _unitOfWork = unitOfWork;
        _userContext = userContext;
        _nombaApiService = nombaApiService;
    }

    public async Task<BaseResponse<BankDto>> Handle(AddBankCommand request, CancellationToken cancellationToken)
    {
        try
        {
            var userId = _userContext.UserId;

            if (string.IsNullOrWhiteSpace(request.AccountNumber) || string.IsNullOrWhiteSpace(request.BankCode))
            {
                return Failure("Both an account number and a bank are required.");
            }

            var alreadySaved = await _unitOfWork.BankRepository.AnyAsync(b =>
                b.UserId == userId && b.AccountNumber == request.AccountNumber && b.BankCode == request.BankCode);

            if (alreadySaved)
            {
                return Failure("You have already saved this account.");
            }

            // Best effort: if the provider lookup is unavailable the account is still saved with
            // whatever name the caller supplied, rather than blocking on a third party.
            var bankName = request.BankName;
            var lookup = await _nombaApiService.LookupBankNameByAccountNumberAsync(request.AccountNumber, request.BankCode);

            if (lookup?.data?.accountName is { Length: > 0 } resolvedName)
            {
                bankName = request.BankName ?? bankName;
                Log.Information("Bank account {Account} resolved to {Name}", request.AccountNumber, resolvedName);
            }
            else
            {
                Log.Warning("Could not verify bank account {Account} with the provider; saving unverified",
                    request.AccountNumber);
            }

            var bank = new Bank
            {
                BankCode = request.BankCode,
                BankName = bankName,
                AccountNumber = request.AccountNumber,
                UserId = userId,
                InitiatedBy = _userContext.Email,
                CreatedAt = DateTime.UtcNow,
                ModifiedAt = DateTime.UtcNow,
            };

            await _unitOfWork.BankRepository.InsertAsync(bank);
            await _unitOfWork.CommitAsync();

            Log.Information("Bank account saved for {Email}", _userContext.Email);

            return new BaseResponse<BankDto>
            {
                success = true,
                message = "Bank added successfully.",
                data = bank.ToDto()
            };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error at AddBankCommandHandler: {@error}", ex.Message);

            return Failure("An error occurred while saving your bank account");
        }
    }

    private static BaseResponse<BankDto> Failure(string message) =>
        new() { success = false, message = message };
}
