namespace Domain.Persistence.Seed
{
    /// <summary>
    /// One administrator to create at start-up, read from the <c>Seeding:Admins</c> section.
    /// </summary>
    /// <remarks>
    /// Administrators are seeded rather than registered: <c>UserRole</c> deliberately has no
    /// Admin member, so there is no way to sign up as one. Adding an entry here and restarting
    /// is the whole process - the account arrives with its email already confirmed and its
    /// profile complete, so the holder only ever logs in.
    /// <para>
    /// A plain <c>Password</c> in appsettings.json is fine for local work and wrong anywhere
    /// else. Configuration providers layer, so the same key can come from user-secrets or from
    /// an environment variable - <c>Seeding__Admins__0__Password</c> - without the file changing.
    /// </para>
    /// </remarks>
    public class AdminSeedAccount
    {
        public string FirstName { get; set; } = string.Empty;

        public string LastName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string? PhoneNumber { get; set; }

        /// <summary>Falls back to the shared seed password when left unset.</summary>
        public string? Password { get; set; }

        public string? StateOfResidence { get; set; }

        public string? EmploymentStatus { get; set; }

        public bool IsUsable() => !string.IsNullOrWhiteSpace(Email) && !string.IsNullOrWhiteSpace(FirstName);
    }
}
