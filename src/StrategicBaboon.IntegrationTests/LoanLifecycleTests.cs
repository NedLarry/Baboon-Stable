using Application.Features.Loans.Commands;
using Application.Features.Loans.Queries;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StrategicBaboon.IntegrationTests;

/// <summary>
/// One end-to-end pass over the money path, through the real HTTP pipeline: authentication,
/// validation, MediatR, EF, the wallet ledger and the loan state machine.
/// </summary>
/// <remarks>
/// Everything here was previously either missing or wrong - there was no repayment endpoint at
/// all, disbursement credited the borrower without debiting anyone, and the marketplace was
/// anonymous. A single test that walks the whole path is what stops any one of those coming
/// back without the others noticing.
/// </remarks>
[TestFixture]
public class LoanLifecycleTests
{
    private const string LenderEmail = "lender@baboon.test";
    private const string BorrowerEmail = "chidi@baboon.test";

    /// <summary>The borrower's seeded virtual account, which the seeder derives from their phone.</summary>
    private const string BorrowerWalletId = "9031000001";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private BaboonApiFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void StartApi()
    {
        if (!BaboonApiFactory.TryReachPostgres(out var detail))
        {
            Assert.Ignore($"No Postgres to run against, so the integration test cannot run: {detail}");
        }

        _factory = new BaboonApiFactory();
        _factory.CreateDatabase();

        // The host migrates and seeds on the first request, so this is where schema or seed
        // failures surface.
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
    }

    [OneTimeTearDown]
    public void StopApi()
    {
        _client?.Dispose();
        _factory?.Dispose();
    }

    [Test]
    public async Task A_loan_runs_from_request_to_settlement_and_the_money_adds_up()
    {
        // ---- the marketplace is not public ----------------------------------------------
        var anonymous = await _client.GetAsync("/api/Loan/loan-list");

        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized),
            "the loan market used to be anonymous while projecting every borrower's email");

        // ---- sign both parties in --------------------------------------------------------
        var borrowerToken = await LogIn(BorrowerEmail);
        var lenderToken = await LogIn(LenderEmail);

        // ---- neither can move money until a PIN exists -----------------------------------
        const string BorrowerPin = "4071";
        const string LenderPin = "8256";

        await Post<object>(borrowerToken, "/api/Accounts/transaction-pin",
            new { pin = BorrowerPin, confirmPin = BorrowerPin }, expectData: false);
        await Post<object>(lenderToken, "/api/Accounts/transaction-pin",
            new { pin = LenderPin, confirmPin = LenderPin }, expectData: false);

        var pinStatus = await Get<TransactionPinStatusDto>(borrowerToken, "/api/Accounts/transaction-pin");
        Assert.That(pinStatus.HasTransactionPin, Is.True);

        var openingBorrowerBalance = await Balance(borrowerToken);
        var openingLenderBalance = await Balance(lenderToken);

        // ---- the borrower is eligible ----------------------------------------------------
        var eligibility = await Get<LoanEligibilityDto>(borrowerToken, "/api/Loan/eligibility");

        Assert.Multiple(() =>
        {
            Assert.That(eligibility.CanApply, Is.True,
                $"the seeded borrower settled their only loan, so they should qualify: {string.Join(" ", eligibility.Reasons)}");
            Assert.That(eligibility.HasTransactionPin, Is.True, "the PIN was just set");
        });

        // ---- they request a loan, in the shape the client sends --------------------------
        const decimal principal = 100_000m;
        const decimal toPayBack = 115_000m;

        var loan = await Post<LoanDetailsDto>(borrowerToken, "/api/Loan", new
        {
            amount = principal,
            amountToPayBack = toPayBack,
            paybackDate = DateTime.UtcNow.AddDays(30),
            loanPurpose = "Restocking inventory",
            // The client's own label. It should be normalised rather than rejected.
            loanType = "Personal-Loan",
        });

        Assert.Multiple(() =>
        {
            Assert.That(loan.Status, Is.EqualTo(LoanApprovalStatus.Initiated));
            Assert.That(loan.LoanType, Is.EqualTo(LoanTypes.Personal), "the client's label should normalise");
            Assert.That(loan.AmountToPayBack, Is.EqualTo(toPayBack), "this used to be accepted and never stored");
            Assert.That(loan.ProposedInterest, Is.EqualTo(15.00m));
        });

        // ---- it shows up on the market, without the borrower's email ---------------------
        var market = await Get<LoanRequestDto[]>(lenderToken, "/api/Loan/loan-list");
        var listed = market.SingleOrDefault(l => l.Id == loan.Id);

        Assert.That(listed, Is.Not.Null, "the new request should be on the market");
        Assert.That(listed!.BorrowerName, Is.EqualTo("Chidi Okeke"));
        Assert.That(JsonSerializer.Serialize(listed), Does.Not.Contain("@"),
            "no email address should reach the market listing");

        // ---- a borrower cannot fund at all: the role filter refuses before the handler ----
        var selfFund = await PostRaw(borrowerToken, $"/api/Loan/{loan.Id}/fund", new { transactionPin = BorrowerPin });

        Assert.That(selfFund.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden),
            "funding is Loaner-only, so a Loanee never reaches the handler's own self-funding check");

        // ---- and the reverse: a lender cannot open a request ------------------------------
        var lenderApplies = await PostRaw(lenderToken, "/api/Loan", new
        {
            amount = 10_000m,
            amountToPayBack = 11_000m,
            paybackDate = DateTime.UtcNow.AddDays(30),
            loanPurpose = "Should never happen",
            loanType = "Personal",
        });

        Assert.That(lenderApplies.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden),
            "a Loaner can approve and fund, never borrow");

        // ---- and a wrong PIN stops the lender cold, before anything moves ----------------
        var wrongPin = await PostRaw(lenderToken, $"/api/Loan/{loan.Id}/fund", new { transactionPin = "9999" });

        Assert.Multiple(async () =>
        {
            Assert.That(wrongPin.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden),
                "a refused PIN is a 403, not a 500");
            Assert.That(await Balance(lenderToken), Is.EqualTo(openingLenderBalance),
                "nothing may move on a failed PIN");
        });

        // ---- the lender funds it ---------------------------------------------------------
        var funded = await Post<FundedLoanDto>(lenderToken, $"/api/Loan/{loan.Id}/fund",
            new { transactionPin = LenderPin });

        Assert.That(funded.Status, Is.EqualTo(LoanApprovalStatus.Disbursed),
            "disbursement used to leave the status on Approved forever");

        // Both sides of the transfer. The old handler credited the borrower and debited nobody.
        Assert.Multiple(async () =>
        {
            Assert.That(await Balance(borrowerToken), Is.EqualTo(openingBorrowerBalance + principal));
            Assert.That(await Balance(lenderToken), Is.EqualTo(openingLenderBalance - principal));
        });

        // ---- overpaying is refused -------------------------------------------------------
        var overpay = await PostRaw(borrowerToken, $"/api/Loan/{loan.Id}/repay",
            new { amount = 500_000m, transactionPin = BorrowerPin });

        Assert.That(overpay.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // ---- a part payment moves it to PendingRepayment ---------------------------------
        var partial = await Post<RepaymentResultDto>(borrowerToken, $"/api/Loan/{loan.Id}/repay",
            new { amount = 50_000m, transactionPin = BorrowerPin });

        Assert.Multiple(() =>
        {
            Assert.That(partial.Status, Is.EqualTo(LoanApprovalStatus.PendingRepayment));
            Assert.That(partial.IsSettled, Is.False);
            Assert.That(partial.OutstandingAmount, Is.EqualTo(65_000m));
            Assert.That(partial.Reference, Does.StartWith("RPY-"), "the server mints the reference, not the client");
        });

        // ---- top the wallet up so the balance covers the rest ----------------------------
        // The loan paid out 100,000 but 115,000 is owed, so the interest has to come from
        // somewhere. Stands in for a provider callback.
        await Post<WalletDto>(borrowerToken, "/api/Payments/fund-wallet", new
        {
            amount = 50_000m,
            narration = "Integration test top-up",
            transactionPin = BorrowerPin,
        });

        // ---- settling it: no amount means pay the balance --------------------------------
        var settlement = await Post<RepaymentResultDto>(borrowerToken, $"/api/Loan/{loan.Id}/repay",
            new { transactionPin = BorrowerPin });

        Assert.Multiple(() =>
        {
            Assert.That(settlement.Status, Is.EqualTo(LoanApprovalStatus.Repaid));
            Assert.That(settlement.IsSettled, Is.True);
            Assert.That(settlement.OutstandingAmount, Is.EqualTo(0m));
            Assert.That(settlement.AmountRepaid, Is.EqualTo(toPayBack));
        });

        // ---- the lender is whole, plus the interest --------------------------------------
        Assert.That(await Balance(lenderToken), Is.EqualTo(openingLenderBalance - principal + toPayBack),
            "the lender should be up by exactly the interest");

        // ---- and both dashboards agree ---------------------------------------------------
        var borrowerDashboard = await Get<UserDashboardDetailsDto>(borrowerToken, "/api/Accounts/user-dashboard");

        Assert.Multiple(() =>
        {
            // Role-shaped: a borrower gets Borrowing and no Lending at all.
            Assert.That(borrowerDashboard.DashboardType, Is.EqualTo("Borrower"));
            Assert.That(borrowerDashboard.Lending, Is.Null, "a borrower has no funded book");
            Assert.That(borrowerDashboard.Borrowing, Is.Not.Null);
            Assert.That(borrowerDashboard.Borrowing!.TotalOutstandingAmount, Is.EqualTo(0m));
            Assert.That(borrowerDashboard.Borrowing.DueLoans, Is.Empty);
            Assert.That(borrowerDashboard.Transactions, Is.Not.Empty,
                "the statement came back empty while the ledger was keyed by email");
            Assert.That(borrowerDashboard.HasTransactionPin, Is.True);
        });

        var lenderDashboard = await Get<UserDashboardDetailsDto>(lenderToken, "/api/Accounts/user-dashboard");

        Assert.Multiple(() =>
        {
            Assert.That(lenderDashboard.DashboardType, Is.EqualTo("Lender"));
            Assert.That(lenderDashboard.Borrowing, Is.Null, "a lender does not borrow");
            Assert.That(lenderDashboard.Lending, Is.Not.Null);
            Assert.That(lenderDashboard.Lending!.TotalDisbursed, Is.GreaterThan(0m));
        });

        var lenderBook = await Get<FundedLoanSummaryDto>(lenderToken, "/api/Loan/funded");

        Assert.Multiple(() =>
        {
            Assert.That(lenderBook.FundedLoans.Any(l => l.LoanId == loan.Id), Is.True,
                "a lender had no read model for their own funded loans at all");
            Assert.That(lenderBook.FundedLoans.Single(l => l.LoanId == loan.Id).OutstandingAmount, Is.EqualTo(0m));
        });

        // ---- the loan belongs to its two parties, and nobody else ------------------------
        var outsiderToken = await LogIn("ngozi@baboon.test");
        var peek = await _client.SendAsync(Request(HttpMethod.Get, outsiderToken, $"/api/Loan/{loan.Id}"));

        Assert.That(peek.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest),
            "a third party should get the same answer as for a loan that does not exist");
    }

    // ---- helpers -------------------------------------------------------------------------

    private static HttpRequestMessage Request(HttpMethod method, string token, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return request;
    }

    private async Task<string> LogIn(string email)
    {
        var response = await _client.PostAsJsonAsync("/api/Accounts/Login", new
        {
            email,
            password = DatabaseSeeder.DefaultPassword,
        });

        var body = await Read<LoginResponseDto>(response);

        Assert.That(body.Token, Is.Not.Null.And.Not.Empty, $"could not sign {email} in");

        return body.Token;
    }

    private async Task<decimal> Balance(string token) =>
        (await Get<WalletDto>(token, "/api/Payments/wallet")).Balance;

    private async Task<T> Get<T>(string token, string url) =>
        await Read<T>(await _client.SendAsync(Request(HttpMethod.Get, token, url)));

    private async Task<HttpResponseMessage> PostRaw(string token, string url, object payload)
    {
        var request = Request(HttpMethod.Post, token, url);
        request.Content = JsonContent.Create(payload);

        return await _client.SendAsync(request);
    }

    private async Task<T> Post<T>(string token, string url, object payload, bool expectData = true) =>
        await Read<T>(await PostRaw(token, url, payload), expectData);

    /// <summary>
    /// Unwraps the BaseResponse envelope, failing with the server's own message rather than a
    /// null reference three assertions later.
    /// </summary>
    private static async Task<T> Read<T>(HttpResponseMessage response, bool expectData = true)
    {
        var raw = await response.Content.ReadAsStringAsync();

        Assert.That(response.IsSuccessStatusCode, Is.True,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery} " +
            $"returned {(int)response.StatusCode}: {raw}");

        var envelope = JsonSerializer.Deserialize<BaseResponse<T>>(raw, Json);

        Assert.That(envelope, Is.Not.Null, $"could not read the response body: {raw}");
        Assert.That(envelope!.success, Is.True, envelope.message);
        if (expectData)
        {
            Assert.That(envelope.data, Is.Not.Null, $"the call succeeded with no payload: {raw}");
        }

        return envelope.data;
    }
}
