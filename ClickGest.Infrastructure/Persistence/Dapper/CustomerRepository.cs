using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Infrastructure.Persistence.Abstractions;
using ClickGest.Shared.Abstractions;
using Dapper;
using MediatR;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public class CustomerRepository : GenericRepository<Customer> , ICustomerRepository
    {
        public CustomerRepository(IDbConnectionFactory factory, IMediator mediator)
        : base(factory, mediator) { }

        public override async Task<Guid> AddAsync(Customer entity, IDbTransaction? transaction = null)
        {


            const string sql = @"
                INSERT INTO Management.""customers"" (
                    id, 
                    full_name, 
                    tax_id,
                    document_type_id,
                    contact_email, 
                    stripe_customer_id, 
                    plan_id, 
                    status_id, 
                    subscription_end_date, 
                    trial_end_date, 
                    is_active, 
                    created_at, 
                    updated_at
                ) VALUES (
                    @Id, 
                    @FullName, 
                    @TaxId, 
                    @DocumentTypeId,
                    @ContactEmail, 
                    @StripeCustomerId, 
                    @PlanId, 
                    @StatusId, 
                    @SubscriptionEndDate, 
                    @TrialEndDate, 
                    @IsActive, 
                    @CreatedAt, 
                    @UpdatedAt
                )
                RETURNING id";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                return await connection.QuerySingleAsync<Guid>(sql, entity, transaction);
            }
            finally
            {
                if (transaction is null)
                {
                    connection.Dispose();
                }
            }
        }


        public async Task<bool> ExistsByTaxIdAsync(string taxId)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                    SELECT EXISTS (
                        SELECT 1 FROM Management.customers 
                        WHERE tax_id = @TaxId
                    );";

            return await connection.ExecuteScalarAsync<bool>(sql, new { TaxId = taxId });
        }

        public async Task<bool> ExistsByContactEmailAsync(string email)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                    SELECT EXISTS (
                        SELECT 1 FROM Management.customers
                        WHERE lower(btrim(contact_email)) = lower(btrim(@Email))
                    );";

            return await connection.ExecuteScalarAsync<bool>(sql, new { Email = email });
        }

    }
}
