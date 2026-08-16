namespace Application.Common.Helpers
{
    /// <summary>
    /// Generates the reference a user quotes back to support. The client used to mint its own
    /// from <c>Date.now()</c>, which referred to nothing on the server and collided for anyone
    /// paying in the same second.
    /// </summary>
    public static class TransactionReference
    {
        /// <summary>
        /// e.g. <c>RPY-20260816-7F3A9C21</c>. The date makes a reference readable at a glance;
        /// the random tail makes it unique without a round trip to the database.
        /// </summary>
        public static string New(string prefix) =>
            $"{prefix}-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        public static string ForRepayment() => New("RPY");

        public static string ForDisbursement() => New("DSB");

        public static string ForFunding() => New("FND");

        public static string ForWithdrawal() => New("WDR");
    }
}
