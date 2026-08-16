using Domain.Dtos;

/// <summary>
/// Everything the dashboard renders, for either role. The borrower half was already here; the
/// lender half was not, which is why a Loaner's dashboard came back empty despite the role
/// being registerable.
/// </summary>
public class UserDashboardDetailsDto
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public IEnumerable<string> Roles { get; set; } = Array.Empty<string>();

    // ---- borrower ----

    public decimal TotalBorrowedAmount { get; set; }

    public decimal TotalOutstandingAmount { get; set; }

    public decimal TotalPaidAmount { get; set; }

    public LoanDetailsDto[] Loans { get; set; } = Array.Empty<LoanDetailsDto>();

    public LoanDetailsDto[] DueLoans { get; set; } = Array.Empty<LoanDetailsDto>();

    /// <summary>The nearest unsettled payback date, or null when nothing is owed.</summary>
    public DateTime? NextRepaymentDate { get; set; }

    public decimal NextRepaymentAmount { get; set; }

    // ---- lender ----

    public FundedLoanDto[] FundedLoans { get; set; } = Array.Empty<FundedLoanDto>();

    public decimal TotalDisbursed { get; set; }

    public decimal OutstandingToCollect { get; set; }

    // ---- shared ----

    public WalletTransactionDto[] Transactions { get; set; } = Array.Empty<WalletTransactionDto>();

    public bool WalletCreated { get; set; }

    public decimal WalletBalance { get; set; }

    public WalletDto? Wallet { get; set; }
}
