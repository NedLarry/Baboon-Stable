using System.Net;
using System.Text;
using System.Text.Json;
using Application.Common.Helpers;

namespace StrategicBaboon.UnitTests.Instantly;

/// <summary>
/// Instantly is reached over HTTP; these replace the network with scripted answers and check
/// both what is sent and how each answer is read. The reading is where money goes wrong: an
/// accepted transfer read as failed is refunded and paid out twice.
/// </summary>
[TestFixture]
public class InstantlyApiServiceTests
{
    private ScriptedHandler _http = null!;

    [SetUp]
    public void SetUp() => _http = new ScriptedHandler();

    [TearDown]
    public void TearDown() => _http.Dispose();

    private InstantlyApiService Service() =>
        new(new HttpClient(_http) { BaseAddress = new Uri("https://instantly.test") });

    private static string Json(object value) => JsonSerializer.Serialize(value);

    private static string VirtualAccount(string reference = "user-1") => Json(new
    {
        id = Guid.NewGuid(), accountReference = reference, customerName = "Chidi Okeke", accountName = "Baboon/Chidi Okeke",
        accountNumber = "1234567897", bankName = "Instantly Test Bank", currency = "NGN", status = "Active",
        createdAt = DateTimeOffset.UtcNow,
    });

    private static string Transfer(string status, string? failureReason = null) => Json(new
    {
        id = Guid.NewGuid(), amount = 500_000, fee = 5_000, reference = "WDR-1", status, failureReason, createdAt = DateTimeOffset.UtcNow,
    });

    private static string Problem(string code, string detail = "detail") => Json(new { title = "t", detail, code });

    // ---- virtual accounts ----------------------------------------------------------------

    [Test]
    public async Task A_virtual_account_is_requested_under_the_users_id()
    {
        _http.Respond(HttpStatusCode.Created, VirtualAccount());

        var account = await Service().CreateNombaVirtualAccountAsync("Chidi Okeke", "user-1", "chidi@baboon.test");

        using var body = JsonDocument.Parse(_http.Requests.Single().Body!);
        Assert.That(body.RootElement.GetProperty("accountReference").GetString(), Is.EqualTo("user-1"));
        Assert.That(body.RootElement.GetProperty("customerEmail").GetString(), Is.EqualTo("chidi@baboon.test"));
        Assert.That(account.code, Is.EqualTo("00"));
        Assert.That(account.data.bankAccountNumber, Is.EqualTo("1234567897"));
        Assert.That(account.data.accountRef, Is.EqualTo("user-1"));
        Assert.That(account.data.bankAccountName, Is.EqualTo("Baboon/Chidi Okeke"));
    }

    // The wallet job is re-run for users without a wallet; Instantly answers 200 with the
    // account it already issued, which must be read exactly like a new one.
    [Test]
    public async Task Re_running_for_the_same_user_returns_the_same_account()
    {
        _http.Respond(HttpStatusCode.OK, VirtualAccount());

        var account = await Service().CreateNombaVirtualAccountAsync("Chidi Okeke", "user-1");

        Assert.That(account.data.bankAccountNumber, Is.EqualTo("1234567897"));
    }

    [Test]
    public async Task A_renamed_user_still_gets_their_existing_account()
    {
        _http.Respond(HttpStatusCode.Conflict, Problem("conflict"));
        _http.Respond(HttpStatusCode.OK, VirtualAccount());

        var account = await Service().CreateNombaVirtualAccountAsync("Chidi O.", "user-1");

        Assert.That(_http.Requests[1].Path, Is.EqualTo("/api/virtual-accounts/by-reference/user-1"));
        Assert.That(account.data.bankAccountNumber, Is.EqualTo("1234567897"));
    }

    [Test]
    public async Task An_outage_returns_null_so_the_job_retries_the_user()
    {
        _http.Fail(new HttpRequestException("connection refused"));

        Assert.That(await Service().CreateNombaVirtualAccountAsync("Chidi Okeke", "user-1"), Is.Null);
    }

    // ---- banks ---------------------------------------------------------------------------

    [Test]
    public async Task Banks_are_mapped_to_the_existing_shape()
    {
        _http.Respond(HttpStatusCode.OK, Json(new[] { new { code = "090267", name = "Kuda Microfinance Bank", currency = "NGN", type = "microfinance" } }));

        var banks = await Service().GetNombaBanksAsync();

        Assert.That(banks.status, Is.True);
        Assert.That(banks.data.Single().code, Is.EqualTo("090267"));
        Assert.That(banks.data.Single().name, Is.EqualTo("Kuda Microfinance Bank"));
    }

    [Test]
    public async Task An_account_lookup_returns_the_banks_name()
    {
        _http.Respond(HttpStatusCode.OK, Json(new { bankCode = "058", bankName = "GTB", accountNumber = "0123456789", accountName = "CHIDI OKEKE" }));

        var lookup = await Service().LookupBankNameByAccountNumberAsync("0123456789", "058");

        Assert.That(lookup.code, Is.EqualTo("00"));
        Assert.That(lookup.data.accountName, Is.EqualTo("CHIDI OKEKE"));
        Assert.That(_http.Requests.Single().Path, Is.EqualTo("/api/banks/resolve?bankCode=058&accountNumber=0123456789"));
    }

    [Test]
    public async Task An_account_the_bank_does_not_know_is_a_definite_no()
    {
        _http.Respond(HttpStatusCode.BadRequest, Problem("account_not_found", "The bank has no account with that number."));

        var lookup = await Service().LookupBankNameByAccountNumberAsync("0000000000", "058");

        Assert.That(lookup.code, Is.EqualTo("99"));
        Assert.That(lookup.data, Is.Null);
    }

    // ---- withdrawals ---------------------------------------------------------------------

    [Test]
    public async Task A_withdrawal_is_sent_in_kobo_under_its_own_reference()
    {
        _http.Respond(HttpStatusCode.Accepted, Transfer("Pending"));

        var result = await Service().TransferFromSubAccount("0123456789", "058", 5_000m, "rent", "WDR-1");

        var sent = _http.Requests.Single();
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.That(sent.Path, Is.EqualTo("/api/transfers"));
        Assert.That(sent.Headers["Idempotency-Key"], Is.EqualTo("WDR-1"));
        Assert.That(body.RootElement.GetProperty("amount").GetInt64(), Is.EqualTo(500_000));
        Assert.That(body.RootElement.GetProperty("reference").GetString(), Is.EqualTo("WDR-1"));
        Assert.That(body.RootElement.GetProperty("bankCode").GetString(), Is.EqualTo("058"));
        Assert.That(result.data.status, Is.EqualTo("PENDING"));
        Assert.That(result.data.amount, Is.EqualTo("5000.00"));
    }

    [Test]
    public void A_withdrawal_without_a_reference_is_refused_before_anything_is_sent()
    {
        Assert.ThrowsAsync<ArgumentException>(() => Service().TransferFromSubAccount("0123456789", "058", 1m, "x"));
        Assert.That(_http.Requests, Is.Empty);
    }

    [Test]
    public void Amounts_finer_than_a_kobo_are_refused_rather_than_rounded() =>
        Assert.Throws<ArgumentException>(() => InstantlyApiService.ToKobo(10.005m));

    [TestCase(HttpStatusCode.BadRequest, "account_not_found")]
    [TestCase(HttpStatusCode.Conflict, "insufficient_balance")]
    public async Task A_refusal_is_reported_as_failed_so_the_caller_refunds(HttpStatusCode status, string code)
    {
        _http.Respond(status, Problem(code, "Refused."));

        var result = await Service().TransferFromSubAccount("0123456789", "058", 5_000m, "rent", "WDR-1");

        Assert.That(result.data.status, Is.EqualTo("FAILED"));
        Assert.That(result.description, Is.EqualTo("Refused."));
    }

    // Nothing here says whether Instantly took the transfer. Reporting FAILED would refund a
    // payout that may already be on its way; the answer must be "unknown" (null).
    [TestCase(HttpStatusCode.InternalServerError)]
    [TestCase(HttpStatusCode.BadGateway)]
    [TestCase(HttpStatusCode.TooManyRequests)]
    public async Task An_ambiguous_answer_is_unknown_not_failed(HttpStatusCode status)
    {
        _http.Respond(status, "");

        Assert.That(await Service().TransferFromSubAccount("0123456789", "058", 5_000m, "rent", "WDR-1"), Is.Null);
    }

    [Test]
    public async Task A_network_failure_is_unknown_not_failed()
    {
        _http.Fail(new TaskCanceledException("timed out"));

        Assert.That(await Service().TransferFromSubAccount("0123456789", "058", 5_000m, "rent", "WDR-1"), Is.Null);
    }

    [TestCase("Succeeded", "SUCCESS")]
    [TestCase("Failed", "FAILED")]
    [TestCase("Processing", "PENDING")]
    public async Task A_retried_withdrawal_reports_the_transfer_that_exists(string instantlyStatus, string expected)
    {
        _http.Respond(HttpStatusCode.UnprocessableEntity, Problem("idempotency_key_reused"));
        _http.Respond(HttpStatusCode.OK, Transfer(instantlyStatus, instantlyStatus == "Failed" ? "account closed" : null));

        var result = await Service().TransferFromSubAccount("0123456789", "058", 5_000m, "rent", "WDR-1");

        Assert.That(_http.Requests[1].Path, Is.EqualTo("/api/transfers/verify/WDR-1"));
        Assert.That(result.data.status, Is.EqualTo(expected));
    }

    // ---- helpers -------------------------------------------------------------------------

    private sealed record SentRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers, string? Body);

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses = new();

        public List<SentRequest> Requests { get; } = new();

        public void Respond(HttpStatusCode status, string body) =>
            _responses.Enqueue(() => new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, body.StartsWith('{') || body.StartsWith('[') ? "application/json" : "text/plain"),
            });

        public void Fail(Exception ex) => _responses.Enqueue(() => throw ex);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value));
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new SentRequest(request.Method.Method, request.RequestUri!.PathAndQuery, headers, body));

            if (_responses.Count == 0)
                throw new InvalidOperationException($"No scripted response for {request.Method} {request.RequestUri}");
            return _responses.Dequeue()();
        }
    }
}
