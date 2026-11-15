namespace Domain.Enums
{
    /// <summary>
    /// The loan products a borrower can pick from. The platform offers personal loans only.
    /// Held as strings rather than an enum because older clients sent looser labels
    /// ("Personal Loan", "Personal-Loan"), and a product list is the sort of thing that grows
    /// from configuration later. <see cref="Normalise"/> is what reconciles the two.
    /// </summary>
    public static class LoanTypes
    {
        public const string Personal = "Personal";

        public static readonly string[] All = { Personal };

        /// <summary>
        /// Maps whatever the caller sent onto one of <see cref="All"/>, or returns null when it
        /// matches nothing. Strips the "-Loan"/" Loan" suffix and any separators, so
        /// "Personal-Loan", "personal loan" and "Personal" all land on the same product.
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
