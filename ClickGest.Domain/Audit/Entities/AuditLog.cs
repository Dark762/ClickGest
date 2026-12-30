using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Entities
{
    public class AuditLog : Entity
    {
        public Guid TenantId { get; private set; }
        public Guid? UserId { get; private set; }
        public string ActionId { get; private set; } = string.Empty;
        public string EntityName { get; private set; } = string.Empty;
        public Guid? EntityId { get; private set; }
        public string? OldValues { get; private set; }
        public string? NewValues { get; private set; }

        private AuditLog() { }

        public static AuditLog Create(Guid tenantId, Guid? userId, string actionId, string entityName, Guid? entityId, string? oldValues, string? newValues)
        {
            if (tenantId == Guid.Empty || userId == Guid.Empty || entityId == Guid.Empty)
                throw new ArgumentException("Los identificadores de auditoría no pueden ser Guid.Empty.");

            return new AuditLog
            {
                TenantId = tenantId,
                UserId = userId,
                ActionId = actionId,
                EntityName = entityName,
                EntityId = entityId,
                OldValues = oldValues,
                NewValues = newValues
            };
        }
    }
}
