namespace Domain.Permissions
{
    public static class Roles
    {
        /// <summary>
        /// A user who lends money on the platform.
        /// </summary>
        public const string Loaner = "Loaner";

        /// <summary>
        /// A user who borrows money from the platform.
        /// </summary>
        public const string Loanee = "Loanee";

        /// <summary>
        /// Back-office user. Not available at registration - seeded only.
        /// </summary>
        public const string Admin = "Admin";

        public static readonly string[] All = { Loaner, Loanee, Admin };
    }
}
