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

        }

        public DbSet<ApplicationUser> ApplicationUsers { get; set; }
        public DbSet<LoanRequest> LoanRequests { get; set; }
        public DbSet<EmailVerification> EmailVerifications { get; set; }

        public DbSet<Wallet> Wallets {get; set;}

        public DbSet<WalletAccount> Accounts {get; set;}

        public DbSet<Bank> Banks {get; set;} 
    }
}
