
using PhoneNumbers;
using Serilog;
using PhoneNumber = PhoneNumbers.PhoneNumber;

namespace Zedvance.Services.Identity.Application.Helpers;

public static class PhoneNumberValidatorHelper
{
    public static string padNumber(string number)
    {
        if (string.IsNullOrWhiteSpace(number)) return string.Empty;

        var numberWithoutCountryCode = number.Substring(4);

        return $"0{numberWithoutCountryCode}";
    }

    public static string stripNumber(string number)
    {
        if (string.IsNullOrWhiteSpace(number)) return null;

        var splitted = number.Split('-');

        if (splitted.Length == 1) return number.Substring(1);

        var toRturn = $"{splitted[0]}{splitted[1]}";

        return toRturn.Substring(1);
    }

    public static bool CustomerPhoneMustBeValid(string phoneNumber)
    {

        try
        {
            if (string.IsNullOrWhiteSpace(phoneNumber)) return false;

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
