using ClickGest.Shared.Results;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Errors
{
    public class CustomerErrors
    {
        public static Error AlreadyExists(string taxId) =>
        new Error("Customer.AlreadyExists", $"El cliente con identificador {taxId} ya está registrado.", ErrorType.Conflict);
    }
}
