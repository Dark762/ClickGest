using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Shared.Abstractions
{
    public interface IGenericRepository<T> where T : Entity
    {
        Task<T?> GetByIdAsync(Guid id);
        Task<IReadOnlyList<T>> GetAllAsync();
        Task<Guid> AddAsync(T entity, IDbTransaction? transaction = null);
        Task UpdateAsync(T entity, IDbTransaction? transaction = null);
        Task DeleteAsync(Guid id, IDbTransaction? transaction = null);
    }
}
