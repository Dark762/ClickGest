using ClickGest.Shared.Abstractions;
using Microsoft.Data.SqlClient;
using Npgsql;
using ClickGest.Infrastructure.Persistence.Context;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public class DapperContext : IDbConnectionFactory
    {
        private readonly string _connectionString;

        public DapperContext(string connectionString)
        {

            _connectionString = PostgresSession.ForBackend(connectionString
                ?? throw new ArgumentNullException(nameof(connectionString)));
        }

        public IDbConnection CreateConnection()
        {
            var connection = new NpgsqlConnection(_connectionString);
            connection.Open();
            return connection;
        }

        public async Task<IDbConnection> CreateConnectionAsync()
        {
            var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            return connection;
        }
    }
}
