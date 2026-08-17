using Application.Services.interfaces;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

namespace Application.Services
{
    public class RequestContext : IRequestContext
    {
        private readonly IHttpContextAccessor _accessor;

        public RequestContext(IHttpContextAccessor accessor)
        {
            _accessor = accessor;
        }

        private HttpContext? Context => _accessor.HttpContext;

        /// <summary>
        /// Prefers X-Forwarded-For: behind a load balancer the socket address is the balancer's,
        /// which is the same value for every user and therefore useless in an audit trail.
        /// </summary>
        public string? IpAddress
        {
            get
            {
                var forwarded = Context?.Request.Headers["X-Forwarded-For"].FirstOrDefault();

                if (!string.IsNullOrWhiteSpace(forwarded))
                {
                    // The header is a chain; the client is the first entry.
                    return forwarded.Split(',')[0].Trim();
                }

                return Context?.Connection.RemoteIpAddress?.ToString();
            }
        }

        public string? UserAgent => Context?.Request.Headers["User-Agent"].FirstOrDefault();

        public string? HttpMethod => Context?.Request.Method;

        public string? Path => Context?.Request.Path.Value;

        public string? Roles
        {
            get
            {
                var roles = Context?.User?.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();

                return roles is { Length: > 0 } ? string.Join(",", roles) : null;
            }
        }

        public string? CorrelationId => Context?.TraceIdentifier;
    }
}
