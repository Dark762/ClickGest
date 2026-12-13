using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Shared.Common
{
    public interface IPasswordHasher
    {
        string Hash(string password);
        bool Verify(string password, string hash);
    }
}
