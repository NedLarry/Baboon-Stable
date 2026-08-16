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

        public string UserId => _httpContextAccessor.HttpContext?.User?.FindFirst("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier").Value;

        public string Email
        {
            get
            {
                object obj = _httpContextAccessor.HttpContext?.User?.FindFirst("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress").Value;
                if (obj == null)
                {
                    HttpContext? httpContext = _httpContextAccessor.HttpContext;
                    if (httpContext == null)
                    {
                        return null;
                    }

                    ClaimsPrincipal user = httpContext.User;
                    if (user == null)
                    {
                        return null;
                    }

                    obj = user.FindFirst("unique_name").Value;
                }

                return (string)obj;
            }
        }

        public string Name => _httpContextAccessor.HttpContext?.User?.FindFirst("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name").Value;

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
