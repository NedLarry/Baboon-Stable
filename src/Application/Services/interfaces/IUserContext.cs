using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.interfaces
{
    public interface IUserContext
    {
        /// <summary>
        /// The signed-in user's id, or null when the caller is anonymous. Nullable because
        /// audit and other cross-cutting code runs on unauthenticated requests too.
        /// </summary>
        string? UserId { get; }

        string? Email { get; }

        string? Name { get; }

        string BearerToken { get; }

        string ActorIp();

        new string ToString();
    }
}
