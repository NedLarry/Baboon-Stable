using Domain.Enums;

namespace Domain.Dtos
{
    public class AdminUserDto
    {
        public string Id { get; set; }

        public string FirstName { get; set; }

        public string LastName { get; set; }

        public string Email { get; set; }

        public string? PhoneNumber { get; set; }

        public bool EmailConfirmed { get; set; }

        public bool WalletCreated { get; set; }

        public IEnumerable<string> Roles { get; set; } = Array.Empty<string>();
    }

    public class AdminWalletDto
    {
        public long Id { get; set; }

        public string WalletIdentifier { get; set; }

        public decimal Balance { get; set; }

        public string UserId { get; set; }

        public string? UserEmail { get; set; }

        public string? BankName { get; set; }

        public string? BankAccountNumber { get; set; }

        public DateTime CreatedAt { get; set; }
    }

    public class AdminLoanDto
    {
        public long Id { get; set; }

        public decimal Amount { get; set; }

        public DateTime PaybackDate { get; set; }

        public LoanApprovalStatus Status { get; set; }

        public string? ApprovedBy { get; set; }

        public string UserId { get; set; }

        public string? UserEmail { get; set; }

        public string? UserFullName { get; set; }

        public DateTime CreatedAt { get; set; }
    }
}
