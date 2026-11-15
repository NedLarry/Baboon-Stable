using Domain.Dtos;
using Serilog;
using System.Security.Cryptography;
using System.Text;

namespace Application.Common.Helpers;

/// <summary>
/// A stand-in for Nomba that answers locally instead of calling out.
/// </summary>
/// <remarks>
/// Selected by <c>NombaConnection:Mode = Mock</c>. It exists so the whole platform runs on a
/// laptop with no credentials and no network: wallets get created at registration, the bank
/// picker is populated, and withdrawals succeed. Without it the wallet-creation job fails for
/// every new user and nobody can transact.
/// <para>
/// Answers are deterministic - the same account name always yields the same virtual account
/// number - so a seeded database and a test both stay reproducible across runs. Swap
/// <c>Mode</c> to <c>Live</c> and <see cref="NombaApiService"/> takes over with no other change.
/// </para>
/// </remarks>
public class MockNombaApiService : INombaApiService
{
    /// <summary>Marks every generated reference, so mock money is obvious in the ledger.</summary>
    private const string MockPrefix = "MOCK";

    private static readonly List<BankInfo> Banks = new()
    {
        new BankInfo { name = "Access Bank", code = "044" },
        new BankInfo { name = "Guaranty Trust Bank", code = "058" },
        new BankInfo { name = "United Bank for Africa", code = "033" },
        new BankInfo { name = "Zenith Bank", code = "057" },
        new BankInfo { name = "First Bank of Nigeria", code = "011" },
        new BankInfo { name = "Kuda Microfinance Bank", code = "090267" },
        new BankInfo { name = "Opay", code = "999992" },
        new BankInfo { name = "Baboon Test Bank", code = "000" },
    };

    public Task<NombaCredentialsResponse> GetNombaCredentialsAsync()
    {
        Log.Information("[MockNomba] issuing a local access token");

        return Task.FromResult(new NombaCredentialsResponse
        {
            code = "00",
            description = "Success",
            data = new NombaCredentialsData
            {
                businessId = "mock-business",
                access_token = $"{MockPrefix}-access-token",
                refresh_token = $"{MockPrefix}-refresh-token",
                expiresAt = DateTime.UtcNow.AddHours(1),
            }
        });
    }

    public async Task<NombaRefreshTokenResponse> RefreshNombaTokenAsync()
    {
        var issued = await GetNombaCredentialsAsync();

        return new NombaRefreshTokenResponse
        {
            code = issued.code,
            description = issued.description,
            data = issued.data,
        };
    }

    public Task<NombaVirtualAccountResponse> CreateNombaVirtualAccountAsync(
        string accountName, string? accountReference = null, string? accountEmail = null)
    {
        // Derived from the name rather than random, so re-seeding a database produces the same
        // account numbers and a test can assert on them.
        var accountNumber = DeterministicAccountNumber(accountName);

        Log.Information("[MockNomba] created virtual account {Account} for {Name}", accountNumber, accountName);

        return Task.FromResult(new NombaVirtualAccountResponse
        {
            code = "00",
            description = "Success",
            data = new NombaVirtualAccountData
            {
                createdAt = DateTime.UtcNow,
                accountHolderId = $"{MockPrefix}-{accountNumber}",
                accountRef = $"{MockPrefix.ToLowerInvariant()}_{Guid.NewGuid():N}"[..24],
                accountName = accountName,
                bankAccountName = accountName,
                bankAccountNumber = accountNumber,
                bankName = "Baboon Test Bank",
                currency = "NGN",
                callbackUrl = string.Empty,
                expired = false,
            }
        });
    }

    public Task<NombaBanksLookup> GetNombaBanksAsync() =>
        Task.FromResult(new NombaBanksLookup
        {
            code = "00",
            description = "Success",
            message = "Banks retrieved",
            status = true,
            data = Banks,
        });

    public Task<NombaBankNameLookupResponse> LookupBankNameByAccountNumberAsync(string accountNumber, string bankCode)
    {
        // Any well-formed account resolves. A real lookup rejects unknown numbers, so the one
        // rule kept here is the shape check - that is what catches a typo in testing.
        if (string.IsNullOrWhiteSpace(accountNumber) || accountNumber.Length != 10 || !accountNumber.All(char.IsAsciiDigit))
        {
            Log.Warning("[MockNomba] rejecting malformed account number {Account}", accountNumber);

            return Task.FromResult(new NombaBankNameLookupResponse
            {
                code = "99",
                description = "Account number must be 10 digits",
                data = null!,
            });
        }

        var bank = Banks.FirstOrDefault(b => b.code == bankCode)?.name ?? "Unknown Bank";

        return Task.FromResult(new NombaBankNameLookupResponse
        {
            code = "00",
            description = "Success",
            data = new BankNameResponse
            {
                accountNumber = accountNumber,
                accountName = $"Test Account ({bank})",
            }
        });
    }

    public Task<NombaTransferResponse> TransferFromSubAccount(
        string destinationAccountNumber, string bankCode, decimal amount, string narration, string? reference = null)
    {
        Log.Information("[MockNomba] transferred {Amount} to {Account} at bank {BankCode}: {Narration}",
            amount, destinationAccountNumber, bankCode, narration);

        return Task.FromResult(new NombaTransferResponse
        {
            code = "00",
            description = "Success",
            data = new TransferData
            {
                amount = amount.ToString("F2"),
                fee = 0,
                timeCreated = DateTime.UtcNow,
                id = $"{MockPrefix}-{Guid.NewGuid():N}"[..24],
                type = "transfer",
                status = "SUCCESS",
                source = "wallet",
            }
        });
    }

    public Task ValidateTokenAsync() => Task.CompletedTask;

    /// <summary>
    /// Stable ten-digit account number for a given name. Hashing rather than a counter, so it
    /// does not depend on the order accounts happen to be created in.
    /// </summary>
    private static string DeterministicAccountNumber(string accountName)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(accountName ?? string.Empty));
        var number = BitConverter.ToUInt32(hash, 0) % 1_000_000_00u;

        return $"90{number:D8}";
    }
}
