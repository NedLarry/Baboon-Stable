namespace Domain.Enums
{
    public enum AuditOutcome
    {
        /// <summary>The action completed.</summary>
        Success = 0,

        /// <summary>Refused by a business rule - wrong PIN, insufficient balance, not eligible.</summary>
        Denied = 1,

        /// <summary>Blew up. The distinction from Denied matters: this one is our fault.</summary>
        Failure = 2,
    }
}
