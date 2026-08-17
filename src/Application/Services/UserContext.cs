using Application.Services.interfaces;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services
{
    public class UserContext : IUserContext
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        // Every accessor below returns null for an anonymous caller rather than throwing.
        // FindFirst returns null when the claim is absent, so the previous ".Value" threw a
        // NullReferenceException on every unauthenticated request. The audit service caught it
        // and dropped the row - which meant login, registration, password reset and email
        // verification produced no audit trail at all, including failed login attempts.
        public string? UserId => Claim(ClaimTypes.NameIdentifier);

        public string? Email => Claim(ClaimTypes.Email) ?? Claim("unique_name");

        public string? Name => Claim(ClaimTypes.Name);

        private string? Claim(string type) =>
            _httpContextAccessor.HttpContext?.User?.FindFirst(type)?.Value;

        public string BearerToken
        {
            get
            {
                HttpContext? httpContext = _httpContextAccessor.HttpContext;
                if (httpContext == null)
                {
                    return null;
                }

                return httpContext.Request.Headers["Authorization"].FirstOrDefault()?.Replace("Bearer ", "", StringComparison.OrdinalIgnoreCase);
            }
        }

        public UserContext(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public string ActorIp()
        {
            HttpContext? httpContext = _httpContextAccessor.HttpContext;
            List<string?> source = ((httpContext != null) ? httpContext.Request.Headers["X-Forwarded-For"].ToList() : null);
            return string.Concat(str2: _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(), str0: source.FirstOrDefault(), str1: " -|- ");
        }

        public override string ToString()
        {
            return $"Email ({Email}), Name - ({Name}), Id - ({UserId})";
        }
    }
}
