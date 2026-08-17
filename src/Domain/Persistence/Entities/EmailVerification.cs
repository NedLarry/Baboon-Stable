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

        /// <summary>
        /// When the most recent verification email went out. The retry job reads this to decide
        /// whether a user is due another one - without it, a five-minute sweep over everyone who
        /// has not verified is a mail loop that would get the sending domain blacklisted.
        /// </summary>
        public DateTime? LastSentAt { get; set; }

        /// <summary>
        /// How many verification emails this address has been sent. Capped, so an address that
        /// never confirms is eventually left alone.
        /// </summary>
        public int SendCount { get; set; }

        /// <summary>Set once the token is redeemed, so the job stops considering this address.</summary>
        public DateTime? ConfirmedAt { get; set; }
    }
}
