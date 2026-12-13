using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using Dapper;
using MediatR;
using Microsoft.AspNetCore.Connections;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public class TenantRepository :  GenericRepository<Tenant> , ITenantRepository
    {
        public TenantRepository(IDbConnectionFactory connectionFactory, IMediator mediator) : base(connectionFactory, mediator)
        {
        }

        public override async Task<Guid> AddAsync(Tenant entity, IDbTransaction? transaction = null)
        {
            const string sql = @"
            INSERT INTO Management.tenants (
                customer_id, commercial_name, legal_name, tax_id, document_type_id,
                address, postal_code, country_id, state_id, city_id, is_subscription_active
            ) VALUES (
                @CustomerId, @CommercialName, @LegalName, @TaxId, @DocumentTypeId,
                @Address, @PostalCode, @CountryId, @StateId, @CityId, @IsSubscriptionActive
            ) RETURNING id;";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                var id = await connection.QuerySingleAsync<Guid>(sql, entity);


                await CommitEventsAsync(entity);

                return id;
            }
            catch
            {
                transaction?.Rollback();
                throw;
            }
            finally
            {
                if (transaction == null) connection.Dispose();
            }

           
        }

        public override Task DeleteAsync(Guid id, IDbTransaction? transaction = null)
        {
            throw new NotImplementedException();
        }

        public override Task<IReadOnlyList<Tenant>> GetAllAsync()
        {
            throw new NotImplementedException();
        }

        public override Task<Tenant?> GetByIdAsync(Guid id)
        {
            throw new NotImplementedException();
        }

        public override Task UpdateAsync(Tenant entity, IDbTransaction? transaction = null)
        {
            throw new NotImplementedException();
        }
    }
}
