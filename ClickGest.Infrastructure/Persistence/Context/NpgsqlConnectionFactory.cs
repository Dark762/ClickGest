using ClickGest.Shared.Abstractions;
using Npgsql;
using System.Data;

namespace ClickGest.Infrastructure.Persistence.Context
{
    public class NpgsqlConnectionFactory : IDbConnectionFactory
    {
        private readonly NpgsqlDataSource _dataSource;

        public NpgsqlConnectionFactory(NpgsqlDataSource dataSource)
        {
            _dataSource = dataSource;
        }

        public async Task<IDbConnection> CreateConnectionAsync()
        {
            return await _dataSource.OpenConnectionAsync();
        }

        public IDbConnection CreateConnection()
        {
            return _dataSource.CreateConnection();
        }
    }
}
