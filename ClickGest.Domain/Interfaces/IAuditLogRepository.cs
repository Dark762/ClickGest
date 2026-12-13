using ClickGest.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Interfaces
{
    public interface IAuditLogRepository
    {
        Task SaveAsync(AuditLog log);
    }
}
