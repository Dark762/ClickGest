using ClickGest.Domain.Entities;
using ClickGest.Domain.ReadModels;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface ITenantUserRepository
    {
        Task AddAsync(TenantUser entity, IDbTransaction? transaction = null);

        Task<IReadOnlyList<TenantMembership>> GetMembershipsByUserIdAsync(Guid userId);

        Task<TenantMembership?> GetMembershipAsync(Guid userId, Guid tenantId);
    }
}
