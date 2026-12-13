using ClickGest.Domain.Entities;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface IRoleRepository
    {
        Task<Guid> AddAsync(Role role, IDbTransaction? transaction = null);
        Task<bool> ExistsByNameAsync(Guid tenantId, string name);
    }
}
