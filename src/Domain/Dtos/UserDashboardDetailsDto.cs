using Domain.Dtos;

namespace Domain.Dtos;

/// <summary>
/// The dashboard, shaped by the caller's role.
/// </summary>
/// <remarks>
/// The two roles do different jobs and need different numbers, so only the relevant section is
/// populated: a Loanee gets <see cref="Borrowing"/> and a Loaner gets <see cref="Lending"/>,
/// and the other is null. Returning both halves to everyone meant a lender's screen read
/// "borrowed 0.00, outstanding 0.00" and a borrower carried a funded book they can never have.
/// <see cref="DashboardType"/> tells the client which one to render.
/// </remarks>
public class UserDashboardDetailsDto
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public IEnumerable<string> Roles { get; set; } = Array.Empty<string>();

    /// <summary><c>Borrower</c> or <c>Lender</c> - which section below is filled in.</summary>
    public string DashboardType { get; set; } = string.Empty;

    /// <summary>Populated for a Loanee; null for a Loaner.</summary>
    public BorrowerDashboardDto? Borrowing { get; set; }

    /// <summary>Populated for a Loaner; null for a Loanee.</summary>
    public LenderDashboardDto? Lending { get; set; }

    // ---- shared: both roles hold a wallet and a statement ----

    public WalletTransactionDto[] Transactions { get; set; } = Array.Empty<WalletTransactionDto>();

    public bool WalletCreated { get; set; }

    public decimal WalletBalance { get; set; }

    public WalletDto? Wallet { get; set; }

    /// <summary>False until the user sets one; the client routes to set-up on false.</summary>
    public bool HasTransactionPin { get; set; }
}

/// <summary>What a Loanee's dashboard shows: what they owe and when.</summary>
public class BorrowerDashboardDto
{
    public decimal TotalBorrowedAmount { get; set; }

    public decimal TotalOutstandingAmount { get; set; }

    public decimal TotalPaidAmount { get; set; }

    public LoanDetailsDto[] Loans { get; set; } = Array.Empty<LoanDetailsDto>();

    public LoanDetailsDto[] DueLoans { get; set; } = Array.Empty<LoanDetailsDto>();

    /// <summary>The nearest unsettled payback date, or null when nothing is owed.</summary>
    public DateTime? NextRepaymentDate { get; set; }

    public decimal NextRepaymentAmount { get; set; }

    /// <summary>Whether they can open another request right now, and why not if not.</summary>
    public bool CanRequestLoan { get; set; }

    public decimal MaximumLoanAmount { get; set; }

    public string CreditRating { get; set; } = "Unrated";
}

/// <summary>What a Loaner's dashboard shows: what they have out and what is coming back.</summary>
public class LenderDashboardDto
{
    public FundedLoanDto[] FundedLoans { get; set; } = Array.Empty<FundedLoanDto>();

    public decimal TotalDisbursed { get; set; }

    public decimal OutstandingToCollect { get; set; }

    public decimal TotalCollected { get; set; }

    public int ActiveLoanCount { get; set; }

    /// <summary>Requests on the market waiting for a lender - what they can act on today.</summary>
    public int OpenRequestsOnMarket { get; set; }
}
