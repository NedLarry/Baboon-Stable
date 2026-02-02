using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Persistence.Base
{
    public class Base
    {
        public long Id { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime ModifiedAt { get; set; }

        public string? InitiatedBy { get; set; }

        public string LastModifiedBy { get; set; }
    }

}
