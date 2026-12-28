using ClickGest.Domain.Entities;
using ClickGest.Domain.ReadModels;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface IRoleRepository
    {
        Task<Guid> AddAsync(Role role, IDbTransaction? transaction = null);

        Task GrantOwnerPermissionsAsync(Guid tenantId, Guid roleId, IDbTransaction? transaction = null);

        Task<bool> ExistsByNameAsync(Guid tenantId, string name);

        Task<RoleSummary?> GetByIdAsync(Guid roleId, Guid tenantId);

        Task<RoleSummary?> GetByNameAsync(Guid tenantId, string name);

        Task<IReadOnlyList<RoleSummary>> GetAllForTenantAsync(Guid tenantId);

        Task<IReadOnlyList<string>> GetMemberPermissionCodesAsync(Guid tenantId, Guid userId);

        Task<IReadOnlyList<string>> GetPermissionCodesAsync(Guid tenantId, Guid roleId);
    }
}
