using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Shared.Abstractions
{
    public interface IDbConnectionFactory
    {
        IDbConnection CreateConnection();
        Task<IDbConnection> CreateConnectionAsync();
    }
}
