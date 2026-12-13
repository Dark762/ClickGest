using ClickGest.Domain.Entities;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface IAuditLogRepository
    {
        Task SaveAsync(AuditLog log, IDbTransaction? transaction = null);
    }
}
