using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.interfaces
{
    public interface IUserContext
    {
        string UserId { get; }

        string Email { get; }

        string Name { get; }

        string BearerToken { get; }

        string ActorIp();

        new string ToString();
    }
}
