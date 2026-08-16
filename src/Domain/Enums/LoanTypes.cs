namespace Domain.Enums
{
    /// <summary>
    /// The loan products a borrower can pick from. Held as strings rather than an enum because
    /// the client's select currently emits inconsistent labels ("Personal Loan", "Business-Loan"),
    /// and a product list is the sort of thing that grows from configuration later.
    /// <see cref="Normalise"/> is what reconciles the two.
    /// </summary>
    public static class LoanTypes
    {
        public const string Personal = "Personal";
        public const string Business = "Business";
        public const string Emergency = "Emergency";
        public const string SalaryAdvance = "SalaryAdvance";

        public static readonly string[] All = { Personal, Business, Emergency, SalaryAdvance };

        /// <summary>
        /// Maps whatever the caller sent onto one of <see cref="All"/>, or returns null when it
        /// matches nothing. Strips the "-Loan"/" Loan" suffix and any separators, so
        /// "Business-Loan", "business loan" and "Business" all land on the same product.
        /// </summary>
        public static string? Normalise(string? loanType)
        {
            if (string.IsNullOrWhiteSpace(loanType))
            {
                return null;
            }

            var stripped = new string(loanType.Where(char.IsLetter).ToArray());

            if (stripped.EndsWith("Loan", StringComparison.OrdinalIgnoreCase) && stripped.Length > 4)
            {
                stripped = stripped[..^4];
            }

            return All.FirstOrDefault(known => string.Equals(known, stripped, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsKnown(string? loanType) => Normalise(loanType) is not null;
    }
}
