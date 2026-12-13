using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Shared.Abstractions;


namespace ClickGest.Domain.Events
{
    public record CustomerCreatedEvent(Customer Customer, Guid? UserId) : IAuditableEvent
    {
        public Guid TenantId => Guid.Empty;

        Guid? IAuditableEvent.UserId => UserId;

        public string ActionId => AuditActions.Create;
        public string EntityName => "Customer";

        public Guid? EntityId => Guid.Empty;

        public object? NewValues => Customer;

        public object? OldValues => null;
    }
}
