using Domain.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Persistence
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole, string>
    {
        public ApplicationDbContext(DbContextOptions options) : base(options)
        {

        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // A borrower's loan history must outlive an accidental user delete rather than
            // vanishing with it, so the FK restricts instead of cascading.
            modelBuilder.Entity<LoanRequest>()
                .HasOne(l => l.User)
                .WithMany()
                .HasForeignKey(l => l.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // WalletTransaction points at ApplicationUser twice. Left to convention both
            // sides would cascade, so deleting a user would take unrelated ledger rows with it.
            modelBuilder.Entity<WalletTransaction>(entity =>
            {
                entity.HasOne(t => t.FromUser)
                    .WithMany()
                    .HasForeignKey(t => t.FromUserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(t => t.ToUser)
                    .WithMany()
                    .HasForeignKey(t => t.ToUserId)
                    .OnDelete(DeleteBehavior.Restrict);

                // A loan's ledger entries are the evidence it was ever funded, so they outlive it.
                entity.HasOne(t => t.LoanRequest)
                    .WithMany()
                    .HasForeignKey(t => t.LoanRequestId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Statements are always read per user and newest first.
                entity.HasIndex(t => t.FromUserId);
                entity.HasIndex(t => t.ToUserId);
            });

            // The loan market lists Initiated rows, and every dashboard reads one borrower's loans.
            modelBuilder.Entity<LoanRequest>(entity =>
            {
                entity.HasIndex(l => l.Status);
                entity.HasIndex(l => l.ApprovedByUserId);
            });

            modelBuilder.Entity<Bank>()
                .HasIndex(b => b.UserId);

            // Balances are read, adjusted and written back. Two concurrent transfers touching
            // the same wallet would otherwise both read the old balance and the second write
            // would silently erase the first. Postgres' xmin turns that into a concurrency
            // exception the handler can report, instead of money quietly appearing.
            modelBuilder.Entity<Wallet>()
                .UseXminAsConcurrencyToken();

            // One PIN per user, enforced by the database rather than by whoever remembers to
            // check first.
            modelBuilder.Entity<TransactionPin>(entity =>
            {
                entity.HasIndex(p => p.UserId).IsUnique();

                entity.HasOne(p => p.User)
                    .WithOne()
                    .HasForeignKey<TransactionPin>(p => p.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Looked up by user (is this person barred, and why) and swept for active entries.
            modelBuilder.Entity<BlacklistEntry>(entity =>
            {
                entity.HasIndex(b => b.UserId);
                entity.HasIndex(b => b.LiftedAt);
            });

            // Audit rows carry the actor as plain strings and hold no foreign key to the user,
            // so deleting an account cannot take the record of what it did with it.
            modelBuilder.Entity<AuditTrail>(entity =>
            {
                entity.HasIndex(a => a.UserId);
                entity.HasIndex(a => a.Action);
                entity.HasIndex(a => a.CreatedAt);
            });
        }

        public DbSet<ApplicationUser> ApplicationUsers { get; set; }
        public DbSet<LoanRequest> LoanRequests { get; set; }
        public DbSet<EmailVerification> EmailVerifications { get; set; }

        public DbSet<Wallet> Wallets {get; set;}

        public DbSet<WalletTransaction> WalletTransactions {get; set;}

        public DbSet<WalletAccount> Accounts {get; set;} //BankAccounts

        public DbSet<Bank> Banks {get; set;}

        public DbSet<TransactionPin> TransactionPins {get; set;}

        public DbSet<AuditTrail> AuditTrails {get; set;}

        public DbSet<BlacklistEntry> BlacklistEntries {get; set;}

    }
}
