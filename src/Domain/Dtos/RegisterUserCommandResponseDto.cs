using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Dtos
{
    public class RegisterUserCommandResponseDto
    {
        public string Email { get; set; }

        public string Role { get; set; }

        /// <summary>
        /// Always true on a fresh account. The client reads this to send the user straight to
        /// the PIN set-up screen after registering, rather than letting them discover the
        /// requirement when a loan request is refused.
        /// </summary>
        public bool RequiresTransactionPin { get; set; } = true;

        /// <summary>Where the client should route next.</summary>
        public string NextStep { get; set; } = "set-transaction-pin";
    }
}
