using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Shared.Abstractions
{
    public interface IAuditableEvent : IDomainEvent
    {
        Guid TenantId { get; }
        Guid? UserId { get; }
        string EntityName { get; }
        string ActionId { get; } 
        Guid? EntityId { get; }
        object? OldValues { get; }
        object? NewValues { get; }
    }
}
