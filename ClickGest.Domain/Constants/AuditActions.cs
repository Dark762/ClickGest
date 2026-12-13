
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Constants
{
    public static class AuditActions
    {
        public const string Create = "CREATE";
        public const string Update = "UPDATE";
        public const string Delete = "DELETE";
        public const string Purge = "PURGE";
        public const string Login = "LOGIN";
        public const string Logout = "LOGOUT";
        public const string Export = "EXPORT";
        public const string FailedLogin = "FAILED_LOGIN";
    }
}
