using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Dtos
{
    public class RegisterUserCommandResponseDto
    {
        public string Email { get; set; }

        public string Role { get; set; }
    }
}
