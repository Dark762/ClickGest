using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Exceptions
{
    public abstract class BaseException : Exception
    {
        protected BaseException(string message) : base(message) { }
    }

    public class NotFoundException : BaseException
    {
        public NotFoundException(string message) : base(message) { }
    }
}
