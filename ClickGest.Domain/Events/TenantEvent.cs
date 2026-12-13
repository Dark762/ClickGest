using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Events
{
    public record TenantCreateEvent(Tenant Tenant) : IAuditableEvent
    {
        public Guid TenantId => Guid.Empty;

        public Guid? UserId => Guid.Empty;

        public string EntityName => "Tenant";

        public string ActionId => AuditActions.Create;

        public Guid? EntityId => Guid.Empty;

        public object? OldValues => null;

        public object? NewValues => Tenant;
    }
}
