using Application.Common.Mapping;
using Domain.Dtos;
using Domain.Enums;
using Domain.Persistence.Entities;

namespace StrategicBaboon.UnitTests.Mapping;

/// <summary>
/// A ledger row has two sides. Which side the reader is on decides whether it renders as a
/// credit or a debit, and who the counterparty is.
/// </summary>
[TestFixture]
public class WalletMappingsTests
{
    private const string Borrower = "borrower-1";
    private const string Lender = "lender-1";

    private static WalletTransaction Transfer() => new()
    {
        Id = 7,
        TransactAmount = 65_000m,
        FromUserId = Borrower,
        ToUserId = Lender,
        FromUser = new ApplicationUser { FirstName = "Chidi", LastName = "Okeke" },
        ToUser = new ApplicationUser { FirstName = "Lucy", LastName = "Lender" },
        Type = WalletTransactionType.Repayment,
        Reference = "RPY-20260816-ABCD1234",
        LoanRequestId = 42,
        CreatedAt = DateTime.UtcNow,
    };

    [Test]
    public void The_payer_sees_a_debit_to_the_payee()
    {
        var dto = Transfer().ToDto(viewerUserId: Borrower);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Direction, Is.EqualTo("Debit"));
            Assert.That(dto.CounterpartyName, Is.EqualTo("Lucy Lender"));
        });
    }

    [Test]
    public void The_payee_sees_a_credit_from_the_payer()
    {
        var dto = Transfer().ToDto(viewerUserId: Lender);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Direction, Is.EqualTo("Credit"));
            Assert.That(dto.CounterpartyName, Is.EqualTo("Chidi Okeke"));
        });
    }

    [Test]
    public void A_third_party_reading_the_row_is_never_shown_a_credit()
    {
        // Not a case the API produces - statements are filtered to the caller - but the
        // mapping should not invent a credit for someone who was not paid.
        Assert.That(Transfer().ToDto("someone-else").Direction, Is.EqualTo("Debit"));
    }

    [Test]
    public void The_loan_link_and_reference_survive_the_mapping()
    {
        var dto = Transfer().ToDto(Borrower);

        Assert.Multiple(() =>
        {
            Assert.That(dto.LoanRequestId, Is.EqualTo(42));
            Assert.That(dto.Reference, Is.EqualTo("RPY-20260816-ABCD1234"));
            Assert.That(dto.Type, Is.EqualTo(WalletTransactionType.Repayment));
        });
    }

    [Test]
    public void A_wallet_carries_the_account_details_a_borrower_pays_into()
    {
        var wallet = new Wallet
        {
            Id = 3,
            WalletIdentifier = "9031000001",
            Balance = 85_000m,
            UserId = Borrower,
            WalletAccount = new WalletAccount
            {
                bankName = "Baboon Test Bank",
                bankAccountName = "Chidi Okeke",
                bankAccountNumber = "9031000001",
                currency = "NGN",
                UserId = Borrower,
            },
        };

        var dto = wallet.ToDto();

        Assert.Multiple(() =>
        {
            Assert.That(dto.Balance, Is.EqualTo(85_000m));
            Assert.That(dto.BankName, Is.EqualTo("Baboon Test Bank"));
            Assert.That(dto.BankAccountNumber, Is.EqualTo("9031000001"));
        });
    }

    [Test]
    public void A_wallet_whose_provider_account_has_not_landed_yet_still_maps()
    {
        // Wallet creation is two steps and the second can be in flight, so the navigation
        // property is legitimately null here rather than a bug to throw on.
        var dto = new Wallet { WalletIdentifier = "pending", Balance = 0m, UserId = Borrower }.ToDto();

        Assert.Multiple(() =>
        {
            Assert.That(dto.BankName, Is.Null);
            Assert.That(dto.Currency, Is.EqualTo("NGN"), "falls back rather than returning empty");
        });
    }

    [Test]
    public void A_saved_bank_maps_without_leaking_its_owner()
    {
        var dto = new Bank
        {
            Id = 5,
            BankCode = "058",
            BankName = "GTBank",
            AccountNumber = "0123456789",
            UserId = Borrower,
        }.ToDto();

        Assert.Multiple(() =>
        {
            Assert.That(dto.AccountNumber, Is.EqualTo("0123456789"));
            Assert.That(typeof(BankDto).GetProperty("UserId"), Is.Null);
        });
    }
}
