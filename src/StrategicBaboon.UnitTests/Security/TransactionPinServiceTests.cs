using Application.Services;
using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.AspNetCore.Identity;
using StrategicBaboon.UnitTests.Fakes;

namespace StrategicBaboon.UnitTests.Security;

/// <summary>
/// A four digit PIN is ten thousand guesses. Everything worth asserting here is about making
/// that number irrelevant: the PIN is never stored, wrong attempts count, and the count leads
/// somewhere.
/// </summary>
[TestFixture]
public class TransactionPinServiceTests
{
    private const string UserId = "user-1";
    private const string GoodPin = "4071";

    private FakeUnitOfWork _unitOfWork = null!;
    private TransactionPinService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _unitOfWork = new FakeUnitOfWork();
        _service = new TransactionPinService(_unitOfWork, new PasswordHasher<ApplicationUser>());
    }

    private async Task GivenAPin(string pin = GoodPin)
    {
        var (succeeded, message) = await _service.SetPinAsync(UserId, pin);

        Assert.That(succeeded, Is.True, message);
    }

    // ---- storage --------------------------------------------------------------------------

    [Test]
    public async Task The_pin_is_never_stored_in_a_form_anyone_can_read()
    {
        await GivenAPin();

        var stored = await _unitOfWork.Pins.GetForUserAsync(UserId);

        Assert.Multiple(() =>
        {
            Assert.That(stored!.PinHash, Is.Not.Null.And.Not.Empty);
            Assert.That(stored.PinHash, Does.Not.Contain(GoodPin), "the PIN must not survive in the hash");
            Assert.That(stored.PinHash.Length, Is.GreaterThan(20), "should be a real PBKDF2 hash, not an encoding");
        });
    }

    [Test]
    public async Task Two_users_with_the_same_pin_get_different_hashes()
    {
        // Per-record salting. Without it, one leaked hash reveals every account using that PIN -
        // and with only ten thousand possible PINs, collisions are the norm, not the exception.
        await GivenAPin();
        await _service.SetPinAsync("user-2", GoodPin);

        var first = await _unitOfWork.Pins.GetForUserAsync(UserId);
        var second = await _unitOfWork.Pins.GetForUserAsync("user-2");

        Assert.That(first!.PinHash, Is.Not.EqualTo(second!.PinHash));
    }

    [Test]
    public async Task HasPin_reports_whether_one_is_set()
    {
        Assert.That(await _service.HasPinAsync(UserId), Is.False);

        await GivenAPin();

        Assert.That(await _service.HasPinAsync(UserId), Is.True);
    }

    // ---- what counts as an acceptable pin ---------------------------------------------------

    [TestCase("123", Description = "too short")]
    [TestCase("12345", Description = "too long")]
    [TestCase("", Description = "empty")]
    [TestCase("40a1", Description = "not all digits")]
    [TestCase("12 4", Description = "whitespace")]
    public async Task A_malformed_pin_is_refused(string pin)
    {
        var (succeeded, message) = await _service.SetPinAsync(UserId, pin);

        Assert.Multiple(() =>
        {
            Assert.That(succeeded, Is.False);
            Assert.That(message, Does.Contain("4 digits"));
        });
    }

    [TestCase("0000")]
    [TestCase("7777")]
    public async Task A_pin_of_one_repeated_digit_is_refused(string pin)
    {
        var (succeeded, _) = await _service.SetPinAsync(UserId, pin);

        Assert.That(succeeded, Is.False);
    }

    [TestCase("1234", Description = "ascending")]
    [TestCase("4321", Description = "descending")]
    [TestCase("6789")]
    public async Task A_running_sequence_is_refused(string pin)
    {
        // The first guesses anyone makes, and the PIN is the only thing between a hijacked
        // session and the wallet.
        var (succeeded, _) = await _service.SetPinAsync(UserId, pin);

        Assert.That(succeeded, Is.False);
    }

    [TestCase("4071")]
    [TestCase("9013")]
    [TestCase("1357")]
    public async Task An_ordinary_pin_is_accepted(string pin)
    {
        var (succeeded, _) = await _service.SetPinAsync(UserId, pin);

        Assert.That(succeeded, Is.True);
    }

    [Test]
    public async Task Setting_a_pin_when_one_exists_is_refused_rather_than_overwriting()
    {
        // Otherwise a stolen session is a stolen wallet: the attacker just sets their own PIN.
        await GivenAPin();

        var (succeeded, message) = await _service.SetPinAsync(UserId, "8256");

        Assert.Multiple(() =>
        {
            Assert.That(succeeded, Is.False);
            Assert.That(message, Does.Contain("change"));
        });
    }

    // ---- verification ------------------------------------------------------------------------

    [Test]
    public async Task The_correct_pin_verifies()
    {
        await GivenAPin();

        var (result, _) = await _service.VerifyAsync(UserId, GoodPin);

        Assert.That(result, Is.EqualTo(PinVerificationResult.Ok));
    }

    [Test]
    public async Task A_user_with_no_pin_is_told_so_rather_than_just_refused()
    {
        // The client uses this to route to the set-up screen instead of showing "wrong PIN"
        // to someone who has never set one.
        var (result, message) = await _service.VerifyAsync(UserId, GoodPin);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(PinVerificationResult.NotSet));
            Assert.That(message, Does.Contain("not set"));
        });
    }

    [TestCase("9999")]
    [TestCase(null)]
    [TestCase("")]
    public async Task A_wrong_or_absent_pin_is_refused_and_counted(string? pin)
    {
        // A blank has to count too, or the lockout is sidestepped by probing with empties.
        await GivenAPin();

        var (result, _) = await _service.VerifyAsync(UserId, pin);
        var stored = await _unitOfWork.Pins.GetForUserAsync(UserId);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(PinVerificationResult.Incorrect));
            Assert.That(stored!.FailedAttempts, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_correct_pin_clears_earlier_failures()
    {
        // So someone who fumbles twice a day does not creep towards a lockout over a week.
        await GivenAPin();

        await _service.VerifyAsync(UserId, "9999");
        await _service.VerifyAsync(UserId, "9998");
        await _service.VerifyAsync(UserId, GoodPin);

        var stored = await _unitOfWork.Pins.GetForUserAsync(UserId);

        Assert.Multiple(() =>
        {
            Assert.That(stored!.FailedAttempts, Is.Zero);
            Assert.That(stored.LastUsedAt, Is.Not.Null);
        });
    }

    [Test]
    public async Task The_pin_locks_after_the_configured_number_of_wrong_attempts()
    {
        await GivenAPin();

        PinVerificationResult last = PinVerificationResult.Ok;

        for (var attempt = 0; attempt < TransactionPinService.MaximumFailedAttempts; attempt++)
        {
            (last, _) = await _service.VerifyAsync(UserId, "9999");
        }

        Assert.That(last, Is.EqualTo(PinVerificationResult.LockedOut),
            $"should lock on attempt {TransactionPinService.MaximumFailedAttempts}");
    }

    [Test]
    public async Task Once_locked_even_the_correct_pin_is_refused()
    {
        // The whole point: knowing the PIN after brute-forcing to it must not help.
        await GivenAPin();

        for (var attempt = 0; attempt < TransactionPinService.MaximumFailedAttempts; attempt++)
        {
            await _service.VerifyAsync(UserId, "9999");
        }

        var (result, message) = await _service.VerifyAsync(UserId, GoodPin);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(PinVerificationResult.LockedOut));
            Assert.That(message, Does.Contain("Try again in"));
        });
    }

    [Test]
    public async Task The_lock_lifts_once_it_expires()
    {
        await GivenAPin();

        for (var attempt = 0; attempt < TransactionPinService.MaximumFailedAttempts; attempt++)
        {
            await _service.VerifyAsync(UserId, "9999");
        }

        // Wind the clock past the lockout rather than waiting fifteen minutes.
        var stored = await _unitOfWork.Pins.GetForUserAsync(UserId);
        stored!.LockedOutUntil = DateTime.UtcNow.AddSeconds(-1);

        var (result, _) = await _service.VerifyAsync(UserId, GoodPin);

        Assert.That(result, Is.EqualTo(PinVerificationResult.Ok));
    }

    // ---- change ------------------------------------------------------------------------------

    [Test]
    public async Task Changing_the_pin_requires_the_current_one()
    {
        await GivenAPin();

        var (succeeded, _) = await _service.ChangePinAsync(UserId, "9999", "8256");

        Assert.That(succeeded, Is.False);
    }

    [Test]
    public async Task Changing_the_pin_works_and_the_old_one_stops_working()
    {
        await GivenAPin();

        var (succeeded, _) = await _service.ChangePinAsync(UserId, GoodPin, "8256");

        Assert.That(succeeded, Is.True);
        Assert.Multiple(async () =>
        {
            Assert.That((await _service.VerifyAsync(UserId, "8256")).Result, Is.EqualTo(PinVerificationResult.Ok));
            Assert.That((await _service.VerifyAsync(UserId, GoodPin)).Result, Is.EqualTo(PinVerificationResult.Incorrect));
        });
    }

    [Test]
    public async Task The_new_pin_must_differ_from_the_current_one()
    {
        await GivenAPin();

        var (succeeded, message) = await _service.ChangePinAsync(UserId, GoodPin, GoodPin);

        Assert.Multiple(() =>
        {
            Assert.That(succeeded, Is.False);
            Assert.That(message, Does.Contain("different"));
        });
    }

    [Test]
    public async Task A_changed_pin_clears_an_existing_lockout()
    {
        // Someone who has been locked out by an attacker guessing must be able to recover by
        // changing it, without waiting the lockout out first.
        await GivenAPin();

        for (var attempt = 0; attempt < TransactionPinService.MaximumFailedAttempts - 1; attempt++)
        {
            await _service.VerifyAsync(UserId, "9999");
        }

        await _service.ChangePinAsync(UserId, GoodPin, "8256");

        var stored = await _unitOfWork.Pins.GetForUserAsync(UserId);

        Assert.Multiple(() =>
        {
            Assert.That(stored!.FailedAttempts, Is.Zero);
            Assert.That(stored.LockedOutUntil, Is.Null);
        });
    }
}
