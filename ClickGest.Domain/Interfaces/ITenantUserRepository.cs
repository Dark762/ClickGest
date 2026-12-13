using ClickGest.Domain.Entities;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface ITenantUserRepository
    {
        Task AddAsync(TenantUser entity, IDbTransaction? transaction = null);
    }
}
