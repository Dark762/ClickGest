using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Domain.ReadModels;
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
                    WHERE lower(btrim(email)) = lower(btrim(@Email))
                );";

            return await connection.ExecuteScalarAsync<bool>(sql, new { Email = email });
        }

        public async Task<UserCredentials?> GetCredentialsByEmailAsync(string email)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    id AS Id,
                    email AS Email,
                    password_hash AS PasswordHash,
                    full_name AS FullName,
                    is_active AS IsActive,
                    (email_verified_at IS NOT NULL) AS EmailVerified
                FROM Security.users
                WHERE lower(btrim(email)) = lower(btrim(@Email))
                LIMIT 1;";

            return await connection.QuerySingleOrDefaultAsync<UserCredentials>(
                sql,
                new { Email = email });
        }

        public async Task<UserCredentials?> GetCredentialsByIdAsync(Guid id)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    id AS Id,
                    email AS Email,
                    password_hash AS PasswordHash,
                    full_name AS FullName,
                    is_active AS IsActive,
                    (email_verified_at IS NOT NULL) AS EmailVerified
                FROM Security.users
                WHERE id = @Id
                LIMIT 1;";

            return await connection.QuerySingleOrDefaultAsync<UserCredentials>(
                sql,
                new { Id = id });
        }
    }
}
