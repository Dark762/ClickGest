using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Events
{
    public record UserCreateEvent(User User) : IAuditableEvent
    {
        public Guid TenantId => Guid.Empty;

        public Guid? UserId => Guid.Empty;

        public string EntityName => "User";

        public string ActionId => AuditActions.Create;

        public Guid? EntityId => Guid.Empty;

        public object? OldValues => null;

        public object? NewValues => User;
    }
}
