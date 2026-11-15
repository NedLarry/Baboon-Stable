using Application.Common.Helpers;
using Domain.Dtos;
using Domain.Persistence;
using Domain.Persistence.Seed;
using Application.Features.Loans.Commands;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace StrategicBaboon.IntegrationTests;

/// <summary>
/// The mock provider, except that the test chooses its answer to the next withdrawal: a status
/// ("SUCCESS", "PENDING", "FAILED"), or null for "no definitive answer".
/// </summary>
public class ScriptedProvider : INombaApiService
{
    public static string? NextTransferStatus { get; set; } = "SUCCESS";

    private readonly MockNombaApiService _mock = new();

    public Task<NombaTransferResponse> TransferFromSubAccount(
        string destinationAccountNumber, string bankCode, decimal amount, string narration, string? reference = null) =>
        Task.FromResult(NextTransferStatus is null
            ? null!
            : new NombaTransferResponse
            {
                code = NextTransferStatus == "FAILED" ? "99" : "00",
                description = NextTransferStatus == "FAILED" ? "Account closed" : "Accepted",
                data = new TransferData { status = NextTransferStatus, id = $"T-{reference}" },
            });

    public Task<NombaCredentialsResponse> GetNombaCredentialsAsync() => _mock.GetNombaCredentialsAsync();

    public Task<NombaRefreshTokenResponse> RefreshNombaTokenAsync() => _mock.RefreshNombaTokenAsync();

    public Task<NombaVirtualAccountResponse> CreateNombaVirtualAccountAsync(
        string accountName, string? accountReference = null, string? accountEmail = null) =>
        _mock.CreateNombaVirtualAccountAsync(accountName, accountReference, accountEmail);

    public Task<NombaBanksLookup> GetNombaBanksAsync() => _mock.GetNombaBanksAsync();

    public Task<NombaBankNameLookupResponse> LookupBankNameByAccountNumberAsync(string accountNumber, string bankCode) =>
        _mock.LookupBankNameByAccountNumberAsync(accountNumber, bankCode);

    public Task ValidateTokenAsync() => _mock.ValidateTokenAsync();
}

public class ScriptedProviderApiFactory : InstantlyWebhookApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<INombaApiService>();
            services.AddScoped<INombaApiService, ScriptedProvider>();
        });
    }
}

/// <summary>
/// What a withdrawal does with each kind of provider answer. The one that matters most: with no
/// definitive answer the money may already have left, so the wallet must stay debited until the
/// provider reports - refunding there is how a payout gets paid twice.
/// </summary>
[TestFixture]
[NonParallelizable]
public class WithdrawalOutcomeTests
{
    private const string BorrowerWallet = "9031000001";
    private const string Pin = "4071";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private ScriptedProviderApiFactory _factory = null!;
    private HttpClient _client = null!;
    private string _token = null!;

    [OneTimeSetUp]
    public async Task StartApi()
    {
        if (!BaboonApiFactory.TryReachPostgres(out var detail))
        {
            Assert.Ignore($"No Postgres to run against, so the integration test cannot run: {detail}");
        }

        _factory = new ScriptedProviderApiFactory();
        _factory.CreateDatabase();
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var login = await _client.PostAsJsonAsync("/api/Accounts/Login", new { email = "chidi@baboon.test", password = DatabaseSeeder.DefaultPassword });
        _token = (await Read<LoginResponseDto>(login)).Data!.Token;
        await Send(HttpMethod.Post, "/api/Accounts/transaction-pin", new { pin = Pin, confirmPin = Pin });
        await Fund(50_000m);
    }

    [OneTimeTearDown]
    public void StopApi()
    {
        ScriptedProvider.NextTransferStatus = "SUCCESS";
        _client?.Dispose();
        _factory?.Dispose();
    }

    [Test]
    public async Task A_refused_withdrawal_is_refunded_straight_away()
    {
        ScriptedProvider.NextTransferStatus = "FAILED";
        var before = await Balance();
        var reversalsBefore = await ReversalCount();

        var result = await Read<TransferResultDto>(await Withdraw(1_000m));

        Assert.That(result.Success, Is.False);
        Assert.That(await Balance(), Is.EqualTo(before));
        Assert.That(await ReversalCount() - reversalsBefore, Is.EqualTo(1));
    }

    [Test]
    public async Task With_no_definitive_answer_the_wallet_stays_debited_until_the_provider_reports()
    {
        ScriptedProvider.NextTransferStatus = null;
        var before = await Balance();
        var reversalsBefore = await ReversalCount();

        var result = await Read<TransferResultDto>(await Withdraw(1_000m));
        var whilePending = await Balance();
        var reversalsWhilePending = await ReversalCount() - reversalsBefore;

        var report = await DeliverTransferFailed(result.Data!.Reference, kobo: 100_000);

        Assert.That(result.Success, Is.True, "the transfer may have gone; the user is told it is being processed");
        Assert.That(result.Message, Does.Contain("being processed"));
        Assert.That(whilePending, Is.EqualTo(before - 1_000m));
        Assert.That(reversalsWhilePending, Is.Zero, "nothing may be refunded on an unknown outcome");
        Assert.That(report.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Balance(), Is.EqualTo(before));
    }

    [Test]
    public async Task An_accepted_withdrawal_that_later_fails_is_reversed_by_the_callback()
    {
        ScriptedProvider.NextTransferStatus = "PENDING";
        var before = await Balance();

        var result = await Read<TransferResultDto>(await Withdraw(2_500m));
        var afterAccept = await Balance();
        await DeliverTransferFailed(result.Data!.Reference, kobo: 250_000);

        Assert.That(result.Success, Is.True);
        Assert.That(afterAccept, Is.EqualTo(before - 2_500m));
        Assert.That(await Balance(), Is.EqualTo(before));
    }

    [Test]
    public async Task A_refusal_followed_by_a_failure_callback_is_still_refunded_once()
    {
        ScriptedProvider.NextTransferStatus = "FAILED";
        var before = await Balance();

        var result = await Read<TransferResultDto>(await Withdraw(700m));
        var reference = await LatestWithdrawalReference();
        await DeliverTransferFailed(reference, kobo: 70_000);

        Assert.That(result.Success, Is.False);
        Assert.That(await Balance(), Is.EqualTo(before));
        Assert.That(await RowsWithReference(WithdrawalReversal.ReferenceFor(reference)), Is.EqualTo(1));
    }

    // ---- helpers -----------------------------------------------------------------------

    private Task<HttpResponseMessage> Withdraw(decimal naira) =>
        Send(HttpMethod.Post, "/api/Payments/transfer-to-bank", new
        {
            accountNumber = BorrowerWallet, bankCode = "058", amount = naira, narration = "test", transactionPin = Pin,
        });

    private async Task Fund(decimal naira)
    {
        var body = Event("virtual_account.credited", new
        {
            accountNumber = BorrowerWallet, amount = (long)(naira * 100), currency = "NGN", sessionId = $"NIP{Guid.NewGuid():N}",
        });
        var response = await Deliver(body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
    }

    private Task<HttpResponseMessage> DeliverTransferFailed(string reference, long kobo) =>
        Deliver(Event("transfer.failed", new { reference, amount = kobo, status = "Failed", failureReason = "Account closed" }));

    private static string Event(string type, object data) => JsonSerializer.Serialize(new
    {
        id = $"evt_{Guid.NewGuid():N}", type, createdAt = DateTimeOffset.UtcNow, livemode = false, data,
    });

    private Task<HttpResponseMessage> Deliver(string body)
    {
        var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Payments/webhooks/instantly")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(InstantlyWebhookVerifier.SignatureHeader,
            $"t={t},v1={InstantlyWebhookVerifier.Compute(InstantlyWebhookApiFactory.WebhookSecret, t, body)}");
        return _client.SendAsync(request);
    }

    private async Task<decimal> Balance() => (await Read<WalletDto>(await Send(HttpMethod.Get, "/api/Payments/wallet"))).Data!.Balance;

    private async Task<int> ReversalCount()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.WalletTransactions.CountAsync(t => t.Reference != null && t.Reference.StartsWith("RVS-WDR-"));
    }

    private async Task<string> LatestWithdrawalReference()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.WalletTransactions
                .Where(t => t.Type == Domain.Enums.WalletTransactionType.Withdrawal)
                .OrderByDescending(t => t.Id)
                .FirstAsync())
            .Reference!;
    }

    private async Task<int> RowsWithReference(string reference)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.WalletTransactions.CountAsync(t => t.Reference == reference);
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string url, object? payload = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (payload is not null)
        {
            request.Content = JsonContent.Create(payload);
        }

        return _client.SendAsync(request);
    }

    private sealed record Envelope<T>(bool Success, string? Message, T? Data);

    /// <summary>Reads the envelope without asserting success - some of these calls are meant to fail.</summary>
    private static async Task<Envelope<T>> Read<T>(HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        var envelope = JsonSerializer.Deserialize<BaseResponse<T>>(raw, Json);
        Assert.That(envelope, Is.Not.Null, raw);
        return new Envelope<T>(envelope!.success, envelope.message, envelope.data);
    }
}
