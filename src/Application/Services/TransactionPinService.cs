using Domain.Persistence.Entities;
using Domain.Repositories.interfaces;
using Microsoft.AspNetCore.Identity;
using Serilog;

namespace Application.Services
{
    public enum PinVerificationResult
    {
        Ok = 0,

        /// <summary>The user has never set one. The client should send them to set it up.</summary>
        NotSet = 1,

        Incorrect = 2,

        /// <summary>Too many wrong attempts; refused until the lockout expires.</summary>
        LockedOut = 3,
    }

    public interface ITransactionPinService
    {
        Task<bool> HasPinAsync(string userId);

        Task<(bool Succeeded, string Message)> SetPinAsync(string userId, string pin);

        Task<(bool Succeeded, string Message)> ChangePinAsync(string userId, string currentPin, string newPin);

        /// <summary>
        /// Checks a PIN and records the attempt. Counts failures towards lockout and clears the
        /// count on success, so this is never a read-only call.
        /// </summary>
        Task<(PinVerificationResult Result, string Message)> VerifyAsync(string userId, string? pin);
    }

    /// <summary>
    /// Sets, changes and checks the transaction PIN.
    /// </summary>
    /// <remarks>
    /// Hashing goes through Identity's <see cref="IPasswordHasher{TUser}"/>, which is PBKDF2 with
    /// a per-record salt and a constant-time comparison. Reusing it rather than hand-rolling
    /// means the PIN gets the same treatment as the password, including the rehash-on-verify path
    /// when the algorithm is upgraded.
    /// </remarks>
    public class TransactionPinService : ITransactionPinService
    {
        /// <summary>Wrong attempts before the PIN locks.</summary>
        public const int MaximumFailedAttempts = 5;

        /// <summary>How long it stays locked. Long enough to make scripting pointless.</summary>
        public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

        public const int PinLength = 4;

        private readonly IUnitOfworkRepository _unitOfWork;
        private readonly IPasswordHasher<ApplicationUser> _hasher;

        public TransactionPinService(IUnitOfworkRepository unitOfWork, IPasswordHasher<ApplicationUser> hasher)
        {
            _unitOfWork = unitOfWork;
            _hasher = hasher;
        }

        public Task<bool> HasPinAsync(string userId) =>
            _unitOfWork.TransactionPinRepository.ExistsForUserAsync(userId);

        public async Task<(bool Succeeded, string Message)> SetPinAsync(string userId, string pin)
        {
            if (!IsWellFormed(pin, out var reason))
            {
                return (false, reason);
            }

            var existing = await _unitOfWork.TransactionPinRepository.GetForUserAsync(userId);

            // Changing a PIN has to prove knowledge of the current one. Letting Set overwrite
            // silently would turn a stolen session into a stolen wallet.
            if (existing is not null)
            {
                return (false, "You already have a transaction PIN. Use the change endpoint instead.");
            }

            var now = DateTime.UtcNow;

            await _unitOfWork.TransactionPinRepository.InsertAsync(new TransactionPin
            {
                UserId = userId,
                PinHash = Hash(pin),
                CreatedAt = now,
                ModifiedAt = now,
            });

            await _unitOfWork.CommitAsync();

            Log.Information("Transaction PIN set for {UserId}", userId);

            return (true, "Transaction PIN created.");
        }

        public async Task<(bool Succeeded, string Message)> ChangePinAsync(string userId, string currentPin, string newPin)
        {
            if (!IsWellFormed(newPin, out var reason))
            {
                return (false, reason);
            }

            var (result, message) = await VerifyAsync(userId, currentPin);

            if (result != PinVerificationResult.Ok)
            {
                return (false, message);
            }

            if (currentPin == newPin)
            {
                return (false, "Your new PIN must be different from the current one.");
            }

            var pin = await _unitOfWork.TransactionPinRepository.GetForUserAsync(userId);

            pin!.PinHash = Hash(newPin);
            pin.FailedAttempts = 0;
            pin.LockedOutUntil = null;
            pin.ModifiedAt = DateTime.UtcNow;

            await _unitOfWork.TransactionPinRepository.UpdateAsync(pin);
            await _unitOfWork.CommitAsync();

            Log.Information("Transaction PIN changed for {UserId}", userId);

            return (true, "Transaction PIN changed.");
        }

        public async Task<(PinVerificationResult Result, string Message)> VerifyAsync(string userId, string? pin)
        {
            var record = await _unitOfWork.TransactionPinRepository.GetForUserAsync(userId);

            if (record is null)
            {
                return (PinVerificationResult.NotSet,
                    "You have not set a transaction PIN yet. Set one before moving money.");
            }

            if (record.LockedOutUntil is { } until && until > DateTime.UtcNow)
            {
                var minutes = Math.Max(1, (int)Math.Ceiling((until - DateTime.UtcNow).TotalMinutes));

                return (PinVerificationResult.LockedOut,
                    $"Too many incorrect PIN attempts. Try again in {minutes} minute(s).");
            }

            // An empty PIN is a wrong PIN, and it counts as an attempt - otherwise the lockout
            // is trivially avoided by probing with blanks.
            var verified = !string.IsNullOrWhiteSpace(pin) &&
                           _hasher.VerifyHashedPassword(null!, record.PinHash, pin) != PasswordVerificationResult.Failed;

            var now = DateTime.UtcNow;

            if (!verified)
            {
                record.FailedAttempts++;
                record.ModifiedAt = now;

                var locked = record.FailedAttempts >= MaximumFailedAttempts;

                if (locked)
                {
                    record.LockedOutUntil = now.Add(LockoutDuration);
                    record.FailedAttempts = 0;
                }

                await _unitOfWork.TransactionPinRepository.UpdateAsync(record);
                await _unitOfWork.CommitAsync();

                Log.Warning("Incorrect transaction PIN for {UserId}. Locked: {Locked}", userId, locked);

                return locked
                    ? (PinVerificationResult.LockedOut,
                        $"Too many incorrect PIN attempts. Try again in {LockoutDuration.TotalMinutes:N0} minutes.")
                    : (PinVerificationResult.Incorrect, "That transaction PIN is incorrect.");
            }

            // A correct PIN wipes the slate, so a user who mistypes twice and then gets it right
            // does not creep towards a lockout over the course of a day.
            if (record.FailedAttempts != 0 || record.LockedOutUntil is not null)
            {
                record.FailedAttempts = 0;
                record.LockedOutUntil = null;
            }

            record.LastUsedAt = now;
            record.ModifiedAt = now;

            await _unitOfWork.TransactionPinRepository.UpdateAsync(record);
            await _unitOfWork.CommitAsync();

            return (PinVerificationResult.Ok, "PIN accepted.");
        }

        /// <summary>
        /// The hasher's user argument is only used by custom implementations; the built-in
        /// PBKDF2 one ignores it, so the PIN never needs the user loaded to be hashed.
        /// </summary>
        private string Hash(string pin) => _hasher.HashPassword(null!, pin);

        private static bool IsWellFormed(string? pin, out string reason)
        {
            if (string.IsNullOrWhiteSpace(pin) || pin.Length != PinLength || !pin.All(char.IsAsciiDigit))
            {
                reason = $"Your transaction PIN must be exactly {PinLength} digits.";
                return false;
            }

            // Rejected because they are the first guesses anyone makes, and a PIN is the only
            // thing between a hijacked session and the wallet.
            if (pin.Distinct().Count() == 1)
            {
                reason = "That PIN is too easy to guess. Avoid repeating the same digit.";
                return false;
            }

            if (IsSequential(pin))
            {
                reason = "That PIN is too easy to guess. Avoid running sequences like 1234.";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        private static bool IsSequential(string pin)
        {
            var ascending = true;
            var descending = true;

            for (var i = 1; i < pin.Length; i++)
            {
                var step = pin[i] - pin[i - 1];

                if (step != 1) ascending = false;
                if (step != -1) descending = false;
            }

            return ascending || descending;
        }
    }
}
