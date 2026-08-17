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

        /// <summary>
        /// A clean pair kept aside for walking the whole flow by hand: one lender with money to
        /// put out, one borrower with no history at all. Held apart from the demo data above so
        /// their state stays predictable - no part-paid loans, nothing already outstanding.
        /// </summary>
        public const string E2ELoanerEmail = "folake.loaner@baboon.test";

        public const string E2ELoaneeEmail = "emeka.loanee@baboon.test";

        /// <summary>Float for the end-to-end lender.</summary>
        private const decimal E2ELoanerFloat = 500_000m;

        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IReadOnlyList<AdminSeedAccount> _admins;

        public DatabaseSeeder(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IEnumerable<AdminSeedAccount>? admins = null)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _admins = (admins ?? Enumerable.Empty<AdminSeedAccount>()).Where(a => a.IsUsable()).ToList();
        }

        public async Task SeedAsync(CancellationToken cancellationToken = default)
        {
            await SeedRolesAsync();

            // Administrators come from configuration and are reconciled on every start, ahead of
            // the all-or-nothing guard below. Adding one to appsettings and restarting is the
            // whole process - they never register, because UserRole has no Admin member.
            await SeedConfiguredAdminsAsync(cancellationToken);

            // Guarded per user rather than by the all-or-nothing check below, so this pair can
            // be added to a database that was already seeded before they existed.
            await SeedEndToEndUsersAsync(cancellationToken);

            // Roles are always reconciled, but the dummy data is only laid down once so that
            // restarting the app does not keep stacking duplicate loans onto the same users.
            if (await _context.Users.AnyAsync(u => u.Email == LenderEmail, cancellationToken))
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

        /// <summary>
        /// Creates the administrators listed under <c>Seeding:Admins</c>, skipping any that
        /// already exist.
        /// </summary>
        /// <remarks>
        /// Idempotent and run on every start, so the list in configuration is the source of
        /// truth. Administrators get no wallet and no bank: they never transact, and every
        /// controller but AdminController refuses them.
        /// </remarks>
        private async Task SeedConfiguredAdminsAsync(CancellationToken cancellationToken)
        {
            if (_admins.Count == 0)
            {
                Log.Warning("No administrators configured under Seeding:Admins - nobody can reach the admin endpoints.");
                return;
            }

            foreach (var admin in _admins)
            {
                if (await _userManager.FindByEmailAsync(admin.Email) is not null)
                {
                    Log.Information("Admin {Email} already present", admin.Email);
                    continue;
                }

                var user = new ApplicationUser
                {
                    UserName = admin.Email,
                    Email = admin.Email,
                    FirstName = admin.FirstName,
                    LastName = admin.LastName,
                    PhoneNumber = admin.PhoneNumber?.TrimStart('+'),
                    // Complete on arrival: an administrator should only ever have to log in.
                    EmailConfirmed = true,
                    StateOfResidence = admin.StateOfResidence ?? "Lagos",
                    EmploymentStatus = admin.EmploymentStatus ?? "Full-time Employed",
                    // No wallet is created for an administrator, so this stays false rather than
                    // leaving the background job trying to open a Nomba account for them forever.
                    WalletCreated = null,
                };

                var result = await _userManager.CreateAsync(user, admin.Password ?? DefaultPassword);

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));

                    // Loud but not fatal: one malformed entry must not stop the app booting.
                    Log.Error("Could not seed admin {Email}: {Errors}", admin.Email, errors);
                    continue;
                }

                await _userManager.AddToRoleAsync(user, Roles.Admin);

                Log.Information("Seeded Admin {Email}", admin.Email);
            }
        }

        /// <summary>
        /// Lays down the two hand-testing accounts, skipping any that already exist.
        /// </summary>
        /// <remarks>
        /// Idempotent on purpose: unlike the demo data this has to be able to run against a
        /// database that has already been seeded, so each user, wallet and bank is checked for
        /// individually rather than behind one guard.
        /// </remarks>
        private async Task SeedEndToEndUsersAsync(CancellationToken cancellationToken)
        {
            var loaner = await EnsureUserAsync(
                "Folake", "Adeyemi", E2ELoanerEmail, "+2348035000001", Roles.Loaner, cancellationToken);

            var loanee = await EnsureUserAsync(
                "Emeka", "Nwachukwu", E2ELoaneeEmail, "+2348035000002", Roles.Loanee, cancellationToken);

            // The lender needs a balance to lend from; the borrower starts empty, which is what
            // makes "fund the wallet, then repay" a real step rather than a formality.
            await EnsureWalletAsync(loaner, E2ELoanerFloat, cancellationToken);
            await EnsureWalletAsync(loanee, 0m, cancellationToken);

            // A saved bank each, so withdrawal is reachable - transfer-to-bank refuses an
            // account the caller has not saved.
            await EnsureBankAsync(loaner, cancellationToken);
            await EnsureBankAsync(loanee, cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
        }

        private async Task<ApplicationUser> EnsureUserAsync(
            string firstName, string lastName, string email, string phoneNumber, string role,
            CancellationToken cancellationToken)
        {
            var existing = await _userManager.FindByEmailAsync(email);

            if (existing is not null)
            {
                Log.Information("Seed user {Email} already present", email);

                return existing;
            }

            var user = await CreateUserAsync(firstName, lastName, email, phoneNumber, role);

            Log.Information("Seeded {Role} {Email}", role, email);

            return user;
        }

        private async Task EnsureWalletAsync(ApplicationUser user, decimal balance, CancellationToken cancellationToken)
        {
            if (await _context.Wallets.AnyAsync(w => w.UserId == user.Id, cancellationToken))
            {
                return;
            }

            await CreateWalletAsync(user, balance);
        }

        private async Task EnsureBankAsync(ApplicationUser user, CancellationToken cancellationToken)
        {
            if (await _context.Banks.AnyAsync(b => b.UserId == user.Id, cancellationToken))
            {
                return;
            }

            CreateBank(user);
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

        private async Task CreateWalletAsync(ApplicationUser user, decimal openingBalance = 0m)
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
                Balance = openingBalance,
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
