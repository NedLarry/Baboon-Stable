using Domain.Persistence.Base;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Persistence.Entities
{
    public class EmailVerification : Base.Base
    {
        public string Email { get; set; }
        public string Token { get; set; }
    }
}
