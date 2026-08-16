
using PhoneNumbers;
using Serilog;
using PhoneNumber = PhoneNumbers.PhoneNumber;

namespace Zedvance.Services.Identity.Application.Helpers;

public static class PhoneNumberValidatorHelper
{
    /// <summary>
    /// Assumed when a number arrives without a country code. The registration form asks for a
    /// phone number and users type the local form, "08012345678" - which
    /// <see cref="EnsurePlusPrefix"/> turned into "+08012345678", a number in no country at all.
    /// Every local-format registration was rejected as an invalid mobile number.
    /// </summary>
    private const string DefaultRegion = "NG";

    /// <summary>
    /// Parses local ("08012345678") and international ("+2348012345678", "2348012345678")
    /// forms alike. Returns null when the number cannot be read.
    /// </summary>
    private static PhoneNumber? TryParse(string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber)) return null;

        try
        {
            var util = PhoneNumberUtil.GetInstance();
            var trimmed = phoneNumber.Trim();

            // A leading 0 is the national trunk prefix, so the number is local and the region
            // supplies the country code. Anything else is treated as already international.
            return trimmed.StartsWith('0')
                ? util.Parse(trimmed, DefaultRegion)
                : util.Parse(EnsurePlusPrefix(trimmed), null);
        }
        catch (Exception ex)
        {
            Log.Information("An error occurred parsing phone number: {PhoneNumber}, error: {ErrorMessage}", phoneNumber, ex.Message);
            return null;
        }
    }

    public static string padNumber(string number)
    {
        if (string.IsNullOrWhiteSpace(number)) return string.Empty;

        var numberWithoutCountryCode = number.Substring(4);

        return $"0{numberWithoutCountryCode}";
    }

    /// <summary>
    /// Normalises any accepted form to country code plus national number with no punctuation -
    /// "2348012345678" - which is what the seeded users already store. The previous version
    /// chopped the first character off whatever it was given, so a local number lost its
    /// leading zero and an international one lost its leading 2.
    /// </summary>
    public static string stripNumber(string number)
    {
        if (string.IsNullOrWhiteSpace(number)) return null;

        var parsed = TryParse(number);

        if (parsed is not null)
        {
            return PhoneNumberUtil.GetInstance()
                .Format(parsed, PhoneNumberFormat.E164)
                .TrimStart('+');
        }

        // Unparseable: keep the digits rather than storing punctuation or losing the value.
        var digits = new string(number.Where(char.IsDigit).ToArray());

        return digits.Length == 0 ? null : digits;
    }

    public static bool CustomerPhoneMustBeValid(string phoneNumber)
    {
        var parsed = TryParse(phoneNumber);

        if (parsed is null) return false;

        var phoneNumberUtil = PhoneNumberUtil.GetInstance();
        var regionCode = phoneNumberUtil.GetRegionCodeForNumber(parsed);

        return phoneNumberUtil.IsValidNumberForRegion(parsed, regionCode);
    }

    public static bool ValidateAssistedOnboardingPhoneNumber(string phoneNumber)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(phoneNumber)) return true;

            phoneNumber = EnsurePlusPrefix(phoneNumber);

            var phoneNumberUtil = PhoneNumberUtil.GetInstance();

            var parsedNumber = phoneNumberUtil.Parse(phoneNumber, null);

            var regionCode = phoneNumberUtil.GetRegionCodeForNumber(parsedNumber);

            var isValid = phoneNumberUtil.IsValidNumberForRegion(parsedNumber, regionCode);

            return isValid;
        }
        catch (Exception ex)
        {
            Log.Information("An error occurred validating phone number: {PhoneNumber}, error: {ErrorMessage}", phoneNumber, ex.Message);
            return false;
        }


    }

    public static string PhoneDigitsMustBeValid<T>(T command)
    {
        var propertyInfo = typeof(T).GetProperty("PhoneNumber");
        if (propertyInfo == null)
            throw new ArgumentException("phoneNumber is required");

        var phoneNumber = propertyInfo.GetValue(command) as string;

        if (string.IsNullOrWhiteSpace(phoneNumber))
            return "phoneNumber is required";

        var phoneNumberUtil = PhoneNumberUtil.GetInstance();

        phoneNumber = EnsurePlusPrefix(phoneNumber);

        var parsedNumber = phoneNumberUtil.Parse(phoneNumber, null);

        var regionCode = phoneNumberUtil.GetRegionCodeForNumber(parsedNumber);

        var sampleNumber = phoneNumberUtil.GetExampleNumber(regionCode);

        return "Invalid Telephone number";
    }

    public static string EnsurePlusPrefix(string phoneNumber)
    {
        phoneNumber = phoneNumber.Trim();

        return phoneNumber.StartsWith("+")
            ? phoneNumber
            : "+" + phoneNumber;
    }

}
