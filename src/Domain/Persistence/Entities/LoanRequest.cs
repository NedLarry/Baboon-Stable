using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations.Schema;

namespace Domain.Persistence.Entities
{
    public class  LoanRequest :  Base.Base
    {
        [Precision(18, 2)]
        public decimal Amount { get; set; }

        /// <summary>
        /// What the borrower undertakes to pay back - principal plus the interest they proposed.
        /// The register command accepted this from the very first version and had nowhere to
        /// store it, so every repayment figure downstream was guesswork.
        /// </summary>
        [Precision(18, 2)]
        public decimal AmountToPayBack { get; set; }

        /// <summary>Running total of what has actually come back, across part payments.</summary>
        [Precision(18, 2)]
        public decimal AmountRepaid { get; set; }

        [NotMapped]
        public decimal OutstandingAmount => Math.Max(0m, AmountToPayBack - AmountRepaid);

        public DateTime PaybackDate { get; set; }

        /// <summary>What the money is for, in the borrower's own words.</summary>
        public string? LoanPurpose { get; set; }

        /// <summary>One of <see cref="Domain.Enums.LoanTypes.All"/>.</summary>
        public string? LoanType { get; set; }

        /// <summary>The lender's email. Kept for display; join on <see cref="ApprovedByUserId"/>.</summary>
        public string? ApprovedBy { get; set; }

        /// <summary>
        /// The lender, as an id. <see cref="ApprovedBy"/> holds an email, which cannot be joined
        /// on and cannot survive the user changing it - so a lender's own funded book was
        /// unbuildable without this.
        /// </summary>
        public string? ApprovedByUserId { get; set; }

        public DateTime? DisbursedAt { get; set; }

        public DateTime? RepaidAt { get; set; }

        public LoanApprovalStatus Status { get; set; }

        /// <summary>
        /// The borrower. Previously a loan was only tagged with the initiator's email on
        /// <see cref="Base.Base.InitiatedBy"/>, which could not be joined on.
        /// </summary>
        public string UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public ApplicationUser User { get; set; }
    }
}
