using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Domain.Dtos;
using Serilog;

namespace Application.Common.Helpers;

/// <summary>Bound from <c>InstantlyConnection</c>.</summary>
public class InstantlyOptions
{
    public const string SectionName = "InstantlyConnection";

    /// <summary>Instantly's API origin, e.g. https://api.instantly.ng.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>The merchant secret key, sk_test_… or sk_live_…. Never in appsettings.json.</summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>The whsec_… secret Instantly returned when the webhook endpoint was set.</summary>
    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>How old a webhook's signed timestamp may be before it is treated as a replay.</summary>
    public int SignatureToleranceSeconds { get; set; } = 300;

    public int TimeoutSeconds { get; set; } = 30;

    public bool IsLiveKey => SecretKey.StartsWith("sk_live_", StringComparison.Ordinal);

    /// <summary>Fails at startup rather than on the first customer's withdrawal.</summary>
    public void Validate()
    {
        var problems = new List<string>();
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out _))
            problems.Add($"{SectionName}:BaseUrl must be an absolute URL");
        if (!SecretKey.StartsWith("sk_test_", StringComparison.Ordinal) && !IsLiveKey)
            problems.Add($"{SectionName}:SecretKey must be an Instantly secret key (sk_test_… or sk_live_…)");
        if (!WebhookSecret.StartsWith("whsec_", StringComparison.Ordinal))
            problems.Add($"{SectionName}:WebhookSecret must be the whsec_… secret Instantly issued for the webhook endpoint");

        if (problems.Count > 0)
            throw new InvalidOperationException("PaymentProvider is Instantly but it is not configured: " + string.Join("; ", problems));
    }
}

/// <summary>
/// <see cref="INombaApiService"/> backed by the Instantly payment gateway, so the rest of the
/// app is unchanged when the provider is swapped. Selected by <c>PaymentProvider = Instantly</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Virtual accounts are Instantly virtual accounts, keyed by the user id, so re-running the
/// wallet job returns the account already issued.</item>
/// <item>Money paid into one arrives as Instantly's <c>virtual_account.credited</c> webhook.</item>
/// <item>Withdrawals are Instantly transfers straight to the bank details, keyed by this app's
/// withdrawal reference. Instantly accepts them and reports the outcome later as
/// <c>transfer.success</c> / <c>transfer.failed</c>; a failure is reversed by that webhook.</item>
/// <item>Instantly authenticates with a static secret key, so the token methods are no-ops.</item>
/// </list>
/// Amounts cross the boundary in kobo; the wallet keeps naira with two decimal places.
/// </remarks>
public class InstantlyApiService : INombaApiService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;

    /// <summary>
    /// <paramref name="http"/> arrives configured with Instantly's base address and the secret
    /// key (see ConfigureServices), so no credentials pass through this class.
    /// </summary>
    public InstantlyApiService(HttpClient http)
    {
        _http = http;
    }

    // ---- authentication: Instantly uses a static key --------------------------------------

    public Task<NombaCredentialsResponse> GetNombaCredentialsAsync() =>
        Task.FromResult(new NombaCredentialsResponse
        {
            code = "00",
            description = "Instantly authenticates every request with its secret key; there is no token to issue.",
            data = new NombaCredentialsData { expiresAt = DateTime.MaxValue },
        });

    public async Task<NombaRefreshTokenResponse> RefreshNombaTokenAsync()
    {
        var issued = await GetNombaCredentialsAsync();
        return new NombaRefreshTokenResponse { code = issued.code, description = issued.description, data = issued.data };
    }

    public Task ValidateTokenAsync() => Task.CompletedTask;

    // ---- virtual accounts ------------------------------------------------------------------

    public async Task<NombaVirtualAccountResponse> CreateNombaVirtualAccountAsync(
        string accountName, string? accountReference = null, string? accountEmail = null)
    {
        // Without a stable reference a retry would issue a second account; with one, Instantly
        // returns the account it already issued for this holder.
        var reference = accountReference is { Length: > 0 } ? accountReference : $"anon-{Guid.NewGuid():N}";

        try
        {
            using var response = await _http.PostAsJsonAsync("/api/virtual-accounts",
                new { accountReference = reference, customerName = accountName, customerEmail = accountEmail }, Json);

            if (response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK)
            {
                return ToNomba(await response.Content.ReadFromJsonAsync<InstantlyVirtualAccount>(Json));
            }

            // The reference already has an account but the name differs (the user renamed
            // themselves between attempts). That account is still theirs.
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                using var existing = await _http.GetAsync($"/api/virtual-accounts/by-reference/{Uri.EscapeDataString(reference)}");
                if (existing.IsSuccessStatusCode)
                {
                    return ToNomba(await existing.Content.ReadFromJsonAsync<InstantlyVirtualAccount>(Json));
                }
            }

            Log.Error("Instantly refused to create a virtual account for {Reference}: {Status} {Detail}",
                reference, (int)response.StatusCode, await DetailAsync(response));
            return null!;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // The wallet job retries users whose wallet is not created yet, so a null here is
            // picked up again on its next pass.
            Log.Error(ex, "Could not create an Instantly virtual account for {Reference}", reference);
            return null!;
        }
    }

    // ---- banks -------------------------------------------------------------------------------

    public async Task<NombaBanksLookup> GetNombaBanksAsync()
    {
        try
        {
            var banks = await _http.GetFromJsonAsync<List<InstantlyBank>>("/api/banks?currency=NGN", Json) ?? new();
            return new NombaBanksLookup
            {
                code = "00",
                description = "Success",
                message = "Banks retrieved",
                status = true,
                data = banks.Select(b => new BankInfo { name = b.Name, code = b.Code, nipCode = b.Code }).ToList(),
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Error(ex, "Could not list banks from Instantly");
            return null!;
        }
    }

    public async Task<NombaBankNameLookupResponse> LookupBankNameByAccountNumberAsync(string accountNumber, string bankCode)
    {
        try
        {
            using var response = await _http.GetAsync(
                $"/api/banks/resolve?bankCode={Uri.EscapeDataString(bankCode)}&accountNumber={Uri.EscapeDataString(accountNumber)}");

            if (response.IsSuccessStatusCode)
            {
                var account = await response.Content.ReadFromJsonAsync<InstantlyResolvedAccount>(Json);
                return new NombaBankNameLookupResponse
                {
                    code = "00",
                    description = "Success",
                    data = new BankNameResponse { accountNumber = account!.AccountNumber, accountName = account.AccountName },
                };
            }

            // The bank answered: no such account (or no such bank). Definite, not an outage.
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                return new NombaBankNameLookupResponse { code = "99", description = await DetailAsync(response), data = null! };
            }

            Log.Error("Instantly account lookup failed: {Status} {Detail}", (int)response.StatusCode, await DetailAsync(response));
            return null!;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Error(ex, "Could not reach Instantly for an account lookup");
            return null!;
        }
    }

    // ---- withdrawals -------------------------------------------------------------------------

    public async Task<NombaTransferResponse> TransferFromSubAccount(
        string destinationAccountNumber, string bankCode, decimal amount, string narration, string? reference = null)
    {
        if (reference is not { Length: > 0 })
        {
            // Without this app's reference the transfer cannot be retried safely, and its
            // webhook could not be matched to the withdrawal it pays.
            throw new ArgumentException("Instantly transfers need the withdrawal's reference.", nameof(reference));
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/transfers")
            {
                Content = JsonContent.Create(new
                {
                    bankCode,
                    accountNumber = destinationAccountNumber,
                    amount = ToKobo(amount),
                    reference,
                    reason = string.IsNullOrWhiteSpace(narration) ? null : narration,
                }, options: Json),
            };
            request.Headers.Add("Idempotency-Key", reference);

            using var response = await _http.SendAsync(request);

            if (response.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK)
            {
                return ToNomba(await response.Content.ReadFromJsonAsync<InstantlyTransfer>(Json), reference);
            }

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
            {
                var problem = await ProblemAsync(response);

                // Refused before anything was sent - a bad account, an unknown bank, or not
                // enough float at Instantly. The caller refunds.
                if (response.StatusCode == HttpStatusCode.BadRequest || problem.Code == "insufficient_balance")
                {
                    if (problem.Code == "insufficient_balance")
                    {
                        Log.Error("Instantly refused withdrawal {Reference}: the platform's balance at Instantly is too low. Top up the float",
                            reference);
                    }

                    return Refused(reference, problem.Detail ?? problem.Title ?? "Transfer refused");
                }

                // Seen before (a retry with a different body): report the transfer that exists.
                using var existing = await _http.GetAsync($"/api/transfers/verify/{Uri.EscapeDataString(reference)}");
                if (existing.IsSuccessStatusCode)
                {
                    return ToNomba(await existing.Content.ReadFromJsonAsync<InstantlyTransfer>(Json), reference);
                }
            }

            // 5xx, 429, or a duplicate we could not look up: whether Instantly took the transfer
            // is unknown, so this must not be reported as a failure.
            Log.Error("Instantly transfer {Reference} had no definitive answer: {Status} {Detail}",
                reference, (int)response.StatusCode, await DetailAsync(response));
            return null!;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Error(ex, "Instantly transfer {Reference} had no definitive answer", reference);
            return null!;
        }
    }

    // ---- mapping -----------------------------------------------------------------------------

    /// <summary>Exact conversion: the wallet never holds fractions of a kobo, and none may be rounded away.</summary>
    public static long ToKobo(decimal naira)
    {
        var kobo = naira * 100m;
        if (kobo != decimal.Truncate(kobo))
            throw new ArgumentException($"{naira} has more than two decimal places.", nameof(naira));
        return checked((long)kobo);
    }

    private static NombaVirtualAccountResponse ToNomba(InstantlyVirtualAccount? account) =>
        account is null
            ? null!
            : new NombaVirtualAccountResponse
            {
                code = "00",
                description = "Success",
                data = new NombaVirtualAccountData
                {
                    createdAt = account.CreatedAt.UtcDateTime,
                    accountHolderId = account.Id.ToString(),
                    accountRef = account.AccountReference,
                    accountName = account.CustomerName,
                    bankAccountName = account.AccountName,
                    bankAccountNumber = account.AccountNumber,
                    bankName = account.BankName,
                    currency = account.Currency,
                    callbackUrl = string.Empty,
                    expired = account.Status != "Active",
                },
            };

    private static NombaTransferResponse ToNomba(InstantlyTransfer? transfer, string reference)
    {
        if (transfer is null)
            return null!;

        var status = transfer.Status switch
        {
            "Succeeded" => "SUCCESS",
            "Failed" => "FAILED",
            _ => "PENDING",
        };

        return new NombaTransferResponse
        {
            code = status == "FAILED" ? "99" : "00",
            description = status == "FAILED" ? transfer.FailureReason ?? "Transfer failed" : "Accepted",
            data = new TransferData
            {
                id = transfer.Id.ToString(),
                amount = (transfer.Amount / 100m).ToString("F2", CultureInfo.InvariantCulture),
                fee = (int)(transfer.Fee / 100),
                status = status,
                type = "transfer",
                source = "instantly",
                timeCreated = transfer.CreatedAt.UtcDateTime,
                meta = new Meta { merchantTxRef = reference },
            },
        };
    }

    private static NombaTransferResponse Refused(string reference, string reason) => new()
    {
        code = "99",
        description = reason,
        data = new TransferData { status = "FAILED", meta = new Meta { merchantTxRef = reference } },
    };

    private static async Task<InstantlyProblem> ProblemAsync(HttpResponseMessage response)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<InstantlyProblem>(Json) ?? new InstantlyProblem();
        }
        catch (JsonException)
        {
            return new InstantlyProblem();
        }
    }

    private static async Task<string> DetailAsync(HttpResponseMessage response)
    {
        var problem = await ProblemAsync(response);
        return problem.Detail ?? problem.Title ?? response.ReasonPhrase ?? "no detail";
    }

    // Only the fields this adapter reads.
    private sealed record InstantlyVirtualAccount(
        Guid Id, string AccountReference, string CustomerName, string AccountName, string AccountNumber,
        string BankName, string Currency, string Status, DateTimeOffset CreatedAt);

    private sealed record InstantlyBank(string Code, string Name, string Currency, string Type);

    private sealed record InstantlyResolvedAccount(string BankCode, string BankName, string AccountNumber, string AccountName);

    private sealed record InstantlyTransfer(
        Guid Id, long Amount, long Fee, string Reference, string Status, string? FailureReason, DateTimeOffset CreatedAt);

    private sealed class InstantlyProblem
    {
        public string? Title { get; set; }

        public string? Detail { get; set; }

        public string? Code { get; set; }
    }
}
