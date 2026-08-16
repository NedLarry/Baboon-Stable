namespace Domain.Enums
{
    /// <summary>
    /// The roles a user may pick at registration. Admin is deliberately absent - it is
    /// seeded rather than self-assigned.
    /// </summary>
    public enum UserRole
    {
        /// <summary>Lends money.</summary>
        Loaner = 0,

        /// <summary>Borrows money.</summary>
        Loanee = 1,
    }
}
