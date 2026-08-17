namespace Domain.Permissions
{
    public static class Roles
    {
        /// <summary>
        /// A user who lends money on the platform. Approves and funds requests; cannot open one.
        /// </summary>
        public const string Loaner = "Loaner";

        /// <summary>
        /// A user who borrows money from the platform. Opens and repays requests; cannot fund one.
        /// </summary>
        public const string Loanee = "Loanee";

        /// <summary>
        /// Back-office user. Seeded from configuration, never registered, and deliberately shut
        /// out of every controller except <c>AdminController</c> - an administrator who can also
        /// approve loans is an administrator who can approve their own.
        /// </summary>
        public const string Admin = "Admin";

        public static readonly string[] All = { Loaner, Loanee, Admin };

        /// <summary>
        /// The two roles that actually transact. Used as
        /// <c>[Authorize(Roles = Roles.PlatformUsers)]</c>, which is what keeps Admin out of the
        /// loan and payment surface - a bare [Authorize] lets any authenticated caller through,
        /// administrators included.
        /// </summary>
        public const string PlatformUsers = Loaner + "," + Loanee;
    }
}
