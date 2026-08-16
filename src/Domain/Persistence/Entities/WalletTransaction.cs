using Domain.Enums;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Persistence.Entities
{
    public class WalletTransaction : Base.Base
    {
        [Precision(18, 2)]
        public decimal TransactAmount { get; set; }

        /// <summary>
        /// <see cref="ApplicationUser.Id"/>, not an email. The foreign keys below have always
        /// said so; the disbursement handler used to write emails into them, which left the
        /// relationship unjoinable and the dashboard's statement wrong.
        /// </summary>
        public string FromUserId { get; set; }

        public string ToUserId { get; set; }

        [ForeignKey(nameof(FromUserId))]
        public virtual ApplicationUser FromUser { get; set; }

        [ForeignKey(nameof(ToUserId))]
        public virtual ApplicationUser ToUser { get; set; }

        /// <summary>What moved the money, so a statement can be read.</summary>
        public WalletTransactionType Type { get; set; }

        /// <summary>
        /// The reference shown to the user and quoted in support. Generated server side - the
        /// client used to invent its own from <c>Date.now()</c>, which referred to nothing.
        /// </summary>
        public string? Reference { get; set; }

        public string? Narration { get; set; }

        /// <summary>Set for disbursements and repayments; null for plain wallet funding.</summary>
        public long? LoanRequestId { get; set; }

        [ForeignKey(nameof(LoanRequestId))]
        public virtual LoanRequest? LoanRequest { get; set; }
    }
}
