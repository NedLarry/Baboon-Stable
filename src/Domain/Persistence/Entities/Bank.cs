using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Domain.Persistence.Entities
{
    public class Bank : Base.Base
    {
        public string BankCode { get; set; }

        public string? BankName { get; set; }

        public string AccountNumber { get; set; }

        public string UserId { get; set; }

        [ForeignKey("UserId")]
        public ApplicationUser User { get; set; }


    }
}
