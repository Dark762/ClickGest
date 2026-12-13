using ClickGest.Infrastructure.Persistence.Abstractions;
using ClickGest.Shared.Abstractions;
using MediatR;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public abstract class GenericRepository<T> : BaseRepository<T>, IGenericRepository<T> where T : 
        Entity
    {
        protected GenericRepository(IDbConnectionFactory connectionFactory, IMediator mediator) : base(connectionFactory, mediator)
        {
        }

        public virtual Task<Guid> AddAsync(T entity, IDbTransaction? transaction = null)
        {
            throw new NotImplementedException();
        }

        public virtual Task DeleteAsync(Guid id, IDbTransaction? transaction = null)
        {
            throw new NotImplementedException();
        }

        public virtual Task<IReadOnlyList<T>> GetAllAsync()
        {
            throw new NotImplementedException();
        }

        public virtual Task<T?> GetByIdAsync(Guid id)
        {
            throw new NotImplementedException();
        }

        public virtual Task UpdateAsync(T entity, IDbTransaction? transaction = null)
        {
            throw new NotImplementedException();
        }
    }
}
