using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Shared.Results
{


    public record Error(string Code, string Message, ErrorType Type)
    {
        public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);
        public static readonly Error NullValue = new("Error.NullValue", "El valor proporcionado es nulo", ErrorType.Failure);
        public static Error Custom(string code, string message, ErrorType type) => new(code, message, type);
    }
}
