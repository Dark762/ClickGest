using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using Dapper;
using MediatR;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public class UserRepository : GenericRepository<User>, IUserRepository
    {
        public UserRepository(IDbConnectionFactory connectionFactory, IMediator mediator) : base(connectionFactory, mediator)
        {
        }

        public override async Task<Guid> AddAsync(User entity, IDbTransaction? transaction = null)
        {
            const string sql = @"
            INSERT INTO Security.users (
                email, 
                password_hash, 
                full_name, 
                is_active
            ) VALUES (
                @Email, 
                @PasswordHash, 
                @FullName, 
                @IsActive
            ) RETURNING id;";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                return await connection.ExecuteScalarAsync<Guid>(sql, entity, transaction);
            }
            finally
            {
                if (transaction is null)
                {
                    connection.Dispose();
                }
            }
        }

        public async Task<bool> ExistsByEmailAsync(string email)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT EXISTS (
                    SELECT 1 FROM Security.users
                    WHERE lower(email) = lower(@Email)
                );";

            return await connection.ExecuteScalarAsync<bool>(sql, new { Email = email });
        }
    }
}
