using Domain.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Dtos
{
    /// <summary>
    /// A loan as the marketplace shows it. Deliberately carries the borrower's display name
    /// rather than their email: this list is the open loan market, and projecting
    /// <c>InitiatedBy</c> handed every borrower's email address to anyone who called it.
    /// </summary>
    public class LoanRequestDto
    {
        public long Id { get; set; }

        public string BorrowerName { get; set; }

        public decimal Amount { get; set; }

        public decimal AmountToPayBack { get; set; }

        /// <summary>Markup over the principal, as a percentage. What the lender is being offered.</summary>
        public decimal ProposedInterest { get; set; }

        public DateTime PaybackDate { get; set; }

        public string? LoanPurpose { get; set; }

        public string? LoanType { get; set; }

        public LoanApprovalStatus Status { get; set; }

        public DateTime CreatedAt { get; set; }
    }

    /// <summary>One loan in full, for the borrower who took it or the lender who funded it.</summary>
    public class LoanDetailsDto : LoanRequestDto
    {
        public decimal AmountRepaid { get; set; }

        public decimal OutstandingAmount { get; set; }

        public string? ApprovedBy { get; set; }

        public DateTime? DisbursedAt { get; set; }

        public DateTime? RepaidAt { get; set; }

        public bool IsDue { get; set; }

        public WalletTransactionDto[] Repayments { get; set; } = Array.Empty<WalletTransactionDto>();
    }

    /// <summary>A loan the signed-in lender funded, for their side of the dashboard.</summary>
    public class FundedLoanDto
    {
        public long LoanId { get; set; }

        public string BorrowerName { get; set; }

        public decimal Amount { get; set; }

        public decimal AmountToPayBack { get; set; }

        public decimal AmountRepaid { get; set; }

        public decimal OutstandingAmount { get; set; }

        public DateTime PaybackDate { get; set; }

        public LoanApprovalStatus Status { get; set; }

        public DateTime? DisbursedAt { get; set; }
    }
}
