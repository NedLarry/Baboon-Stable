namespace Application.Services.interfaces
{
    /// <summary>
    /// The parts of the incoming HTTP request the audit trail needs.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="IUserContext"/>, which answers "who is this". Audit runs on
    /// anonymous and failed requests too, so everything here degrades to null rather than
    /// throwing - a missing user agent must never be the reason an audit row is lost.
    /// </remarks>
    public interface IRequestContext
    {
        string? IpAddress { get; }

        string? UserAgent { get; }

        string? HttpMethod { get; }

        string? Path { get; }

        /// <summary>Comma-separated role claims, denormalised for the audit row.</summary>
        string? Roles { get; }

        /// <summary>ASP.NET Core's trace identifier, tying the row to the request's log lines.</summary>
        string? CorrelationId { get; }
    }
}
