using Domain.Persistence.Entities;

public class UserDashboardDetailsDto
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string PhoneNumber { get; set; } = string.Empty;

    public decimal TotalBorrowedAmount { get; set; }

    public decimal TotalOutstandingAmount { get; set; }

    public decimal TotalPaidAmount { get; set; }

    public LoanRequest[]? Loans { get; set; }

    public LoanRequest[]? DueLoans { get; set; }

    public WalletTransaction[]? Transactions { get; set; }

    public bool WalletCreated { get; set; }
}