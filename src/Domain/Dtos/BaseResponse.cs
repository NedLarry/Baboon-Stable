using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Domain.Dtos
{
    public class BaseResponse<T>
    {
        public bool success { get; set; }

        public string message { get; set; }

        public T data { get; set; }
    }

    public class BaseResponse
    {
        public bool success { get; set; }

        public string message { get; set; }
    }
}
