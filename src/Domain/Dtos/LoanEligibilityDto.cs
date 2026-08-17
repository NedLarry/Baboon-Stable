namespace Domain.Dtos
{
    /// <summary>
    /// Whether the caller may open a new loan request, and why not if they may not. The apply
    /// screen asks for this before it renders the form, so a refusal has to be explainable
    /// rather than a bare false.
    /// </summary>
    public class LoanEligibilityDto
    {
        public bool CanApply { get; set; }

        /// <summary>Every rule the caller currently fails. Empty when <see cref="CanApply"/> is true.</summary>
        public List<string> Reasons { get; set; } = new();

        /// <summary>
        /// Broken out from <see cref="Reasons"/> so the client can route straight to the PIN
        /// set-up screen rather than parsing a sentence to work out what to do next.
        /// </summary>
        public bool HasTransactionPin { get; set; }

        public decimal MaximumAmount { get; set; }

        public int OutstandingLoanCount { get; set; }

        public decimal OutstandingAmount { get; set; }

        /// <summary>
        /// Placeholder score derived from repayment history. Stands in for a real bureau check.
        /// </summary>
        public int CreditScore { get; set; }

        public string CreditRating { get; set; } = "Unrated";
    }

    /// <summary>The caller's own profile, as the profile screen edits it.</summary>
    public class UserProfileDto
    {
        public string UserId { get; set; }

        public string FirstName { get; set; }

        public string LastName { get; set; }

        public string Email { get; set; }

        public string? PhoneNumber { get; set; }

        public string? StateOfResidence { get; set; }

        public string? EmploymentStatus { get; set; }

        public string? BVN { get; set; }

        public string? NIN { get; set; }

        public bool EmailConfirmed { get; set; }

        public bool WalletCreated { get; set; }

        public IEnumerable<string> Roles { get; set; } = Array.Empty<string>();
    }
}
