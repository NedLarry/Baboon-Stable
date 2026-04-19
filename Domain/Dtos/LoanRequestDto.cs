using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Dtos
{
    public class LoanRequestDto
    {
        public long Id { get; set; }

        public string InitiatedBy { get; set; }

        public decimal Amount { get; set; }

        public DateTime PaybackDate { get; set; }
    }
}
