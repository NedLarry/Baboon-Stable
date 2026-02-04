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

        public string FromUserId { get; set; }

        public string ToUserId { get; set; }

        [ForeignKey(nameof(FromUserId))]
        [NotMapped]
        public virtual ApplicationUser FromUser { get; set; } 

        [ForeignKey(nameof(ToUserId))]
        [NotMapped]
        public virtual ApplicationUser ToUser { get; set; } 
    }
}
