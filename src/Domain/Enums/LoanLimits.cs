namespace Domain.Enums
{
    /// <summary>
    /// Platform-wide bounds on a loan request, in naira. Shared by the request validator and the
    /// eligibility service so the two cannot drift apart.
    /// </summary>
    public static class LoanLimits
    {
        /// <summary>The most any borrower may request, whatever their history.</summary>
        public const decimal MaximumRequestAmount = 100_000m;
    }
}
