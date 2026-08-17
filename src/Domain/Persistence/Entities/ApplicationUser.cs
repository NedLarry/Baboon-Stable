using Microsoft.AspNetCore.Identity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Persistence.Entities
{
    public class ApplicationUser : IdentityUser
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string? BVN { get; set; }
        public string? NIN { get; set; }

        // EmailConfirmed is deliberately NOT redeclared here. It used to be, which created two
        // properties of that name: UserManager.ConfirmEmailAsync and IsEmailConfirmedAsync are
        // compiled against the IdentityUser constraint and so read and wrote the base one, while
        // EF mapped and persisted the derived one. Confirmation only appeared to work because
        // ValidateEmailTokenCommand set the derived property by hand straight afterwards, and
        // IsEmailConfirmedAsync answered false for everyone regardless. Inheriting it leaves one
        // property, one column, and one answer.

        public string? RefreshToken { get; set; }
        public DateTime? RefreshTokenExpiryTime { get; set; }

        public bool? WalletCreated { get; set; } = false;

        /// <summary>
        /// Collected by the registration form. Both were silently dropped before, because
        /// neither the command nor this entity had anywhere to put them.
        /// </summary>
        public string? StateOfResidence { get; set; }

        public string? EmploymentStatus { get; set; }

        /// <summary>
        /// Set when the user defaults past the grace period. A blacklisted user cannot open
        /// a new loan request.
        /// </summary>
        public bool IsBlacklisted { get; set; }
    }
}
