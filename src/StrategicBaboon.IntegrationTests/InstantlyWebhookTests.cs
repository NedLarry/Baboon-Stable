using Application.Common.Helpers;
using Domain.Dtos;
using Domain.Persistence;
using Domain.Persistence.Seed;
using Application.Features.Loans.Commands;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace StrategicBaboon.IntegrationTests;

/// <summary>The real host with an Instantly webhook secret configured (test mode).</summary>
public class InstantlyWebhookApiFactory : BaboonApiFactory
{
    public const string WebhookSecret = "whsec_integration-test";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["InstantlyConnection:WebhookSecret"] = WebhookSecret,
                ["InstantlyConnection:SecretKey"] = "sk_test_integration",
            }));
    }
}

/// <summary>
/// Instantly's callbacks against the real stack: the signature check, the handlers, and the
/// Postgres row-version that makes concurrent deliveries safe. Instantly delivers at least once
/// and retries anything that is not a 2xx, so every assertion here is about money moving
/// exactly once however the deliveries arrive.
/// </summary>
[TestFixture]
public class InstantlyWebhookTests
{
    private const string BorrowerEmail = "chidi@baboon.test";
    private const string BorrowerWallet = "9031000001";
    private const string BorrowerBank = "058";
    private const string Pin = "4071";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private InstantlyWebhookApiFactory _factory = null!;
    private HttpClient _client = null!;
    private string _token = null!;

    [OneTimeSetUp]
    public async Task StartApi()
    {
        if (!BaboonApiFactory.TryReachPostgres(out var detail))
        {
            Assert.Ignore($"No Postgres to run against, so the integration test cannot run: {detail}");
        }

        _factory = new InstantlyWebhookApiFactory();
        _factory.CreateDatabase();
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var login = await _client.PostAsJsonAsync("/api/Accounts/Login", new { email = BorrowerEmail, password = DatabaseSeeder.DefaultPassword });
        _token = (await Read<LoginResponseDto>(login)).Token;
        await Send(HttpMethod.Post, "/api/Accounts/transaction-pin", new { pin = Pin, confirmPin = Pin });
    }

    [OneTimeTearDown]
    public void StopApi()
    {
        _client?.Dispose();
        _factory?.Dispose();
    }

    // ---- money arriving ----------------------------------------------------------------

    [Test]
    public async Task A_transfer_into_the_virtual_account_credits_the_wallet_once()
    {
        var before = await Balance();
        var session = $"NIP{Guid.NewGuid():N}";
        var body = Credited(session, kobo: 500_000);

        var first = await Deliver(body);
        var repeat = await Deliver(body);

        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK), await first.Content.ReadAsStringAsync());
        Assert.That(repeat.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Balance(), Is.EqualTo(before + 5_000m));
        Assert.That(await RowsWithReference(session), Is.EqualTo(1));
    }

    [Test]
    public async Task Concurrent_deliveries_of_one_transfer_credit_it_once()
    {
        var before = await Balance();
        var session = $"NIP{Guid.NewGuid():N}";
        var body = Credited(session, kobo: 120_000);

        // Some lose the wallet's row-version race and answer 503; Instantly would retry those.
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Deliver(body)));
        var retries = await Task.WhenAll(responses.Where(r => !r.IsSuccessStatusCode).Select(_ => Deliver(body)));

        Assert.That(responses.Concat(retries).All(r => r.StatusCode is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable), Is.True);
        Assert.That(retries.All(r => r.IsSuccessStatusCode), Is.True);
        Assert.That(await Balance(), Is.EqualTo(before + 1_200m));
        Assert.That(await RowsWithReference(session), Is.EqualTo(1));
    }

    [Test]
    public async Task A_forged_or_unsigned_delivery_moves_nothing()
    {
        var before = await Balance();
        var body = Credited($"NIP{Guid.NewGuid():N}", kobo: 10_000_000);

        var forged = await Deliver(body, secret: "whsec_attacker");
        var unsigned = await Deliver(body, signed: false);

        Assert.That(forged.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(unsigned.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Balance(), Is.EqualTo(before));
    }

    [Test]
    public async Task A_live_event_at_this_test_deployment_moves_nothing()
    {
        var before = await Balance();

        var response = await Deliver(Credited($"NIP{Guid.NewGuid():N}", kobo: 100_000, livemode: true));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), "acknowledged, so Instantly does not retry it");
        Assert.That(await Balance(), Is.EqualTo(before));
    }

    [Test]
    public async Task A_credit_for_an_account_with_no_wallet_yet_is_retried_not_dropped()
    {
        var response = await Deliver(Credited($"NIP{Guid.NewGuid():N}", kobo: 100_000, accountNumber: "1111111111"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    // ---- withdrawals the bank later rejects ----------------------------------------------

    [Test]
    public async Task A_failed_withdrawal_is_reversed_once()
    {
        await Fund(5_000m);
        var reference = await Withdraw(2_000m);
        var afterWithdrawal = await Balance();
        var body = TransferFailed(reference, kobo: 200_000);

        var first = await Deliver(body);
        var repeat = await Deliver(body);

        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK), await first.Content.ReadAsStringAsync());
        Assert.That(repeat.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Balance(), Is.EqualTo(afterWithdrawal + 2_000m));
        Assert.That(await RowsWithReference(WithdrawalReversal.ReferenceFor(reference)), Is.EqualTo(1));
    }

    [Test]
    public async Task Concurrent_failure_reports_reverse_a_withdrawal_once()
    {
        await Fund(5_000m);
        var reference = await Withdraw(1_500m);
        var afterWithdrawal = await Balance();
        var body = TransferFailed(reference, kobo: 150_000);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Deliver(body)));
        var retries = await Task.WhenAll(responses.Where(r => !r.IsSuccessStatusCode).Select(_ => Deliver(body)));

        Assert.That(retries.All(r => r.IsSuccessStatusCode), Is.True);
        Assert.That(await Balance(), Is.EqualTo(afterWithdrawal + 1_500m));
        Assert.That(await RowsWithReference(WithdrawalReversal.ReferenceFor(reference)), Is.EqualTo(1));
    }

    [Test]
    public async Task A_failure_report_for_a_different_amount_reverses_nothing()
    {
        await Fund(5_000m);
        var reference = await Withdraw(1_000m);
        var afterWithdrawal = await Balance();

        var response = await Deliver(TransferFailed(reference, kobo: 9_900_000));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), "acknowledged and logged for review, not retried");
        Assert.That(await Balance(), Is.EqualTo(afterWithdrawal));
    }

    [Test]
    public async Task A_failure_report_for_an_unknown_withdrawal_is_acknowledged()
    {
        var response = await Deliver(TransferFailed("WDR-NOPE", kobo: 100));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_success_report_changes_nothing()
    {
        await Fund(5_000m);
        var reference = await Withdraw(500m);
        var afterWithdrawal = await Balance();

        var response = await Deliver(Event("transfer.success", new { reference, amount = 50_000, status = "Succeeded" }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Balance(), Is.EqualTo(afterWithdrawal));
    }

    // ---- helpers -----------------------------------------------------------------------

    private static string Event(string type, object data, bool livemode = false) => JsonSerializer.Serialize(new
    {
        id = $"evt_{Guid.NewGuid():N}", type, createdAt = DateTimeOffset.UtcNow, livemode, data,
    });

    private static string Credited(string sessionId, long kobo, bool livemode = false, string accountNumber = BorrowerWallet) =>
        Event("virtual_account.credited", new
        {
            accountNumber, amount = kobo, fee = kobo / 100, netAmount = kobo - kobo / 100, currency = "NGN",
            sessionId, senderName = "CHIDI OKEKE", narration = "wallet top-up",
        }, livemode);

    private static string TransferFailed(string reference, long kobo) =>
        Event("transfer.failed", new { reference, amount = kobo, status = "Failed", failureReason = "The destination account is closed." });

    private Task<HttpResponseMessage> Deliver(string body, string secret = InstantlyWebhookApiFactory.WebhookSecret, bool signed = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/Payments/webhooks/instantly")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (signed)
        {
            var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            request.Headers.Add(InstantlyWebhookVerifier.SignatureHeader, $"t={t},v1={InstantlyWebhookVerifier.Compute(secret, t, body)}");
        }

        return _client.SendAsync(request);
    }

    private async Task Fund(decimal naira)
    {
        var response = await Deliver(Credited($"NIP{Guid.NewGuid():N}", kobo: (long)(naira * 100)));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
    }

    /// <summary>A real withdrawal through the API. The test host's provider is the mock, which pays on the spot.</summary>
    private async Task<string> Withdraw(decimal naira)
    {
        var result = await Read<TransferResultDto>(await Send(HttpMethod.Post, "/api/Payments/transfer-to-bank", new
        {
            accountNumber = BorrowerWallet, bankCode = BorrowerBank, amount = naira, narration = "test", transactionPin = Pin,
        }));
        return result.Reference;
    }

    private async Task<decimal> Balance() => (await Read<WalletDto>(await Send(HttpMethod.Get, "/api/Payments/wallet"))).Balance;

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

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        Assert.That(response.IsSuccessStatusCode, Is.True, $"{response.RequestMessage?.RequestUri?.PathAndQuery} returned {(int)response.StatusCode}: {raw}");
        var envelope = JsonSerializer.Deserialize<BaseResponse<T>>(raw, Json);
        Assert.That(envelope?.success, Is.True, raw);
        return envelope!.data!;
    }
}
