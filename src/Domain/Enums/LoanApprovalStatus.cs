using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Enums
{
    public enum LoanApprovalStatus
    {
        Initiated = 0,
        Approved,
        Disbursed,

        // Appended so the existing values keep their stored numbers.

        /// <summary>Disbursed and awaiting repayment.</summary>
        PendingRepayment,

        /// <summary>Paid back in full.</summary>
        Repaid,
    }

    public static class LoanApprovalStatusExtensions
    {
        /// <summary>
        /// The borrower has the money and still owes it. Disbursement lands on
        /// <see cref="LoanApprovalStatus.Disbursed"/>; a part payment moves it to
        /// <see cref="LoanApprovalStatus.PendingRepayment"/>; settling it moves it to
        /// <see cref="LoanApprovalStatus.Repaid"/>. Both middle states are debt, so every query
        /// that asks "what is owed" goes through here rather than listing them again.
        /// </summary>
        public static bool IsOutstanding(this LoanApprovalStatus status) =>
            status is LoanApprovalStatus.Disbursed or LoanApprovalStatus.PendingRepayment;

        /// <summary>Money has moved for this loan, whether or not it is settled.</summary>
        public static bool IsFunded(this LoanApprovalStatus status) =>
            status.IsOutstanding() || status == LoanApprovalStatus.Repaid;
    }
}
 