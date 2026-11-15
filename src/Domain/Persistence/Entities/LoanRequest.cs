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
        public decimal OutstandingAmount => Math.Max(0m, TotalPayable - AmountRepaid);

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

        // ---- due reminders ---------------------------------------------------------------

        /// <summary>
        /// When each reminder went out. Stamped rather than counted so the job is idempotent:
        /// it runs every fifteen minutes and must not re-send the seven-day notice on every pass
        /// for the whole day that the loan is seven days out.
        /// </summary>
        public DateTime? SevenDayNoticeSentAt { get; set; }

        public DateTime? ThreeDayNoticeSentAt { get; set; }

        public DateTime? TwentyFourHourNoticeSentAt { get; set; }

        // ---- overdue accrual -------------------------------------------------------------

        /// <summary>
        /// Working days of penalty charged so far, capped at the configured window. Counted in
        /// working days because that is how the charge was specified - weekends do not accrue.
        /// </summary>
        public int OverdueAccrualDays { get; set; }

        /// <summary>The penalty accumulated on top of <see cref="AmountToPayBack"/>.</summary>
        [Precision(18, 2)]
        public decimal OverdueCharge { get; set; }

        /// <summary>
        /// Date of the last accrual, so a job running hourly charges once per working day rather
        /// than twenty-four times.
        /// </summary>
        public DateTime? LastOverdueAccrualOn { get; set; }

        /// <summary>
        /// Frozen on the final accrual day. Once set, the debt stops growing and this is the
        /// figure that closes the loan.
        /// </summary>
        [Precision(18, 2)]
        public decimal? FinalAmountToPay { get; set; }

        public DateTime? FinalAmountSetAt { get; set; }

        /// <summary>When the borrower was told they had gone overdue and been blacklisted.</summary>
        public DateTime? OverdueNoticeSentAt { get; set; }

        /// <summary>When the frozen final amount was sent to the borrower.</summary>
        public DateTime? FinalAmountNoticeSentAt { get; set; }

        /// <summary>
        /// Everything owed: the agreed repayment plus any penalty, or the frozen final figure
        /// once accrual has finished.
        /// </summary>
        [NotMapped]
        public decimal TotalPayable => FinalAmountToPay ?? (AmountToPayBack + OverdueCharge);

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
