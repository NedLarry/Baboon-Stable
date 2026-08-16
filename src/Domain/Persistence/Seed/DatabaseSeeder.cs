using Domain.Enums;
using Domain.Permissions;
using Domain.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Domain.Persistence.Seed
{
    /// <summary>
    /// Creates the Identity roles the application depends on, plus a set of dummy users and
    /// their related wallet, bank and loan records for local development.
    /// </summary>
    public class DatabaseSeeder
    {
        public const string DefaultPassword = "Password123";

        /// <summary>Spending money for the seeded lender, so loans can be funded in testing.</summary>
        private const decimal LenderFloat = 2_000_000m;

        private const string AdminEmail = "admin@baboon.test";
        private const string LenderEmail = "lender@baboon.test";

        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        public DatabaseSeeder(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        public async Task SeedAsync(CancellationToken cancellationToken = default)
        {
            await SeedRolesAsync();

            // Roles are always reconciled, but the dummy data is only laid down once so that
            // restarting the app does not keep stacking duplicate loans onto the same users.
            if (await _context.Users.AnyAsync(u => u.Email == AdminEmail, cancellationToken))
            {
                Log.Information("Seed data already present, skipping");
                return;
            }

            // UserManager commits each user on its own, so without an explicit transaction a
            // later failure would leave orphaned users behind and the guard above would then
            // skip the retry, wedging the database half-seeded.
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                await SeedDataAsync(cancellationToken);

                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        private async Task SeedDataAsync(CancellationToken cancellationToken)
        {
            var admin = await CreateUserAsync("Ada", "Admin", AdminEmail, "+2348030000001", Roles.Admin);
            var lender = await CreateUserAsync("Lucy", "Lender", LenderEmail, "+2348030000002", Roles.Loaner);

            var borrowers = new[]
            {
                await CreateUserAsync("Chidi", "Okeke", "chidi@baboon.test", "+2348031000001", Roles.Loanee),
                await CreateUserAsync("Ngozi", "Eze", "ngozi@baboon.test", "+2348031000002", Roles.Loanee),
                await CreateUserAsync("Tunde", "Bello", "tunde@baboon.test", "+2348031000003", Roles.Loanee),
                await CreateUserAsync("Amara", "Nwosu", "amara@baboon.test", "+2348031000004", Roles.Loanee),
            };

            foreach (var borrower in borrowers)
            {
                await CreateWalletAsync(borrower);
                CreateBank(borrower);
            }

            await CreateWalletAsync(lender);

            // One loan per borrower, covering every funded state: two settled, one disbursed and
            // untouched, one part paid. Between them they exercise the due, history and funded
            // book queries without any of them coming back empty.
            var loans = new[]
            {
                BuildLoan(borrowers[0], 150_000m, daysAgo: 90, LoanApprovalStatus.Repaid, lender, LoanTypes.Business, "Restocking inventory"),
                BuildLoan(borrowers[1], 80_000m, daysAgo: 60, LoanApprovalStatus.Repaid, lender, LoanTypes.Personal, "School fees"),
                BuildLoan(borrowers[2], 250_000m, daysAgo: 20, LoanApprovalStatus.Disbursed, lender, LoanTypes.Business, "Equipment purchase"),
                BuildLoan(borrowers[3], 45_000m, daysAgo: 10, LoanApprovalStatus.PendingRepayment, lender, LoanTypes.Emergency, "Medical bills"),
            };

            await _context.LoanRequests.AddRangeAsync(loans, cancellationToken);

            // Loan ids are needed on the ledger rows, and they are only assigned on save.
            await _context.SaveChangesAsync(cancellationToken);

            foreach (var loan in loans)
            {
                AddTransaction(lender.Id, loan.UserId, loan.Amount, loan.CreatedAt,
                    WalletTransactionType.Disbursement, loan.Id, $"Loan #{loan.Id} disbursement");

                if (loan.AmountRepaid > 0m)
                {
                    AddTransaction(loan.UserId, lender.Id, loan.AmountRepaid, loan.RepaidAt ?? loan.ModifiedAt,
                        WalletTransactionType.Repayment, loan.Id, $"Loan #{loan.Id} repayment");
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            await CreditWalletsForOutstandingLoansAsync(loans, lender, cancellationToken);

            Log.Information(
                "Seeded {UserCount} users ({BorrowerCount} borrowers), {LoanCount} loans - {Repaid} repaid, {Pending} pending repayment",
                borrowers.Length + 2, borrowers.Length, loans.Length,
                loans.Count(l => l.Status == LoanApprovalStatus.Repaid),
                loans.Count(l => l.Status == LoanApprovalStatus.PendingRepayment));
        }

        private async Task SeedRolesAsync()
        {
            foreach (var role in Roles.All)
            {
                if (!await _roleManager.RoleExistsAsync(role))
                {
                    await _roleManager.CreateAsync(new IdentityRole(role));
                    Log.Information("Created role {Role}", role);
                }
            }
        }

        private async Task<ApplicationUser> CreateUserAsync(
            string firstName, string lastName, string email, string phoneNumber, string role)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FirstName = firstName,
                LastName = lastName,
                PhoneNumber = phoneNumber.TrimStart('+'),
                EmailConfirmed = true,
                WalletCreated = true,
            };

            var result = await _userManager.CreateAsync(user, DefaultPassword);
            if (!result.Succeeded)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"Could not seed user {email}: {errors}");
            }

            await _userManager.AddToRoleAsync(user, role);

            return user;
        }

        private async Task CreateWalletAsync(ApplicationUser user)
        {
            var account = new WalletAccount
            {
                accountName = $"{user.FirstName} {user.LastName}",
                bankAccountName = $"{user.FirstName} {user.LastName}",
                bankAccountNumber = $"90{user.PhoneNumber?[^8..]}",
                bankName = "Baboon Test Bank",
                currency = "NGN",
                accountRef = $"seed_{Guid.NewGuid():N}"[..24],
                accountHolderId = user.Id,
                createdAt = DateTime.UtcNow,
                UserId = user.Id,
            };

            await _context.Accounts.AddAsync(account);

            await _context.Wallets.AddAsync(new Wallet
            {
                Balance = 0m,
                UserId = user.Id,
                WalletIdentifier = account.bankAccountNumber,
                WalletAccount = account,
            });
        }

        private void CreateBank(ApplicationUser user)
        {
            _context.Banks.Add(new Bank
            {
                BankCode = "058",
                BankName = "Baboon Test Bank",
                AccountNumber = $"90{user.PhoneNumber?[^8..]}",
                UserId = user.Id,
            });
        }

        private static LoanRequest BuildLoan(
            ApplicationUser borrower,
            decimal amount,
            int daysAgo,
            LoanApprovalStatus status,
            ApplicationUser lender,
            string loanType,
            string purpose)
        {
            var takenOn = DateTime.UtcNow.AddDays(-daysAgo);
            var settled = status == LoanApprovalStatus.Repaid;
            var toPayBack = RepaymentAmount(amount);

            return new LoanRequest
            {
                Amount = amount,
                AmountToPayBack = toPayBack,
                // A part paid loan has covered a third of what it owes; a settled one, all of it.
                AmountRepaid = status switch
                {
                    LoanApprovalStatus.Repaid => toPayBack,
                    LoanApprovalStatus.PendingRepayment => decimal.Round(toPayBack / 3m, 2),
                    _ => 0m,
                },
                // Settled loans fell due in the past; outstanding ones are still ahead.
                PaybackDate = settled ? takenOn.AddDays(30) : DateTime.UtcNow.AddDays(30),
                LoanType = loanType,
                LoanPurpose = purpose,
                Status = status,
                ApprovedBy = lender.Email,
                ApprovedByUserId = lender.Id,
                DisbursedAt = takenOn,
                RepaidAt = settled ? takenOn.AddDays(30) : null,
                UserId = borrower.Id,
                InitiatedBy = borrower.Email,
                CreatedAt = takenOn,
                ModifiedAt = takenOn,
            };
        }

        private void AddTransaction(
            string fromUserId,
            string toUserId,
            decimal amount,
            DateTime occurredAt,
            WalletTransactionType type,
            long loanRequestId,
            string narration)
        {
            _context.WalletTransactions.Add(new WalletTransaction
            {
                TransactAmount = amount,
                FromUserId = fromUserId,
                ToUserId = toUserId,
                Type = type,
                Reference = $"SEED-{type.ToString().ToUpperInvariant()[..3]}-{loanRequestId:D6}",
                Narration = narration,
                LoanRequestId = loanRequestId,
                CreatedAt = occurredAt,
                ModifiedAt = occurredAt,
            });
        }

        /// <summary>
        /// Outstanding loans left money sitting in the borrower's wallet; repaid ones did not.
        /// The lender keeps a float so their funded book can grow during testing.
        /// </summary>
        private async Task CreditWalletsForOutstandingLoansAsync(
            IEnumerable<LoanRequest> loans, ApplicationUser lender, CancellationToken cancellationToken)
        {
            foreach (var loan in loans.Where(l => l.Status.IsOutstanding()))
            {
                var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == loan.UserId, cancellationToken);
                if (wallet is not null)
                {
                    // Less whatever they have already paid back.
                    wallet.Balance += loan.Amount - loan.AmountRepaid;
                }
            }

            var lenderWallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == lender.Id, cancellationToken);
            if (lenderWallet is not null)
            {
                lenderWallet.Balance += LenderFloat;
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        private static decimal RepaymentAmount(decimal principal) => decimal.Round(principal * 1.10m, 2);
    }
}
