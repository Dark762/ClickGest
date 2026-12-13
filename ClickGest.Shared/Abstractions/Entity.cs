using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Shared.Abstractions
{
    public abstract class Entity
    {
        public Guid Id { get; protected set; }
        public DateTime CreatedAt { get; protected set; }
        public DateTime? UpdatedAt { get; set; }

        protected Entity()
        {
            Id = Guid.NewGuid();
            CreatedAt = DateTime.UtcNow;
        }

        private readonly List<IAuditableEvent> _auditableEvent = new();
        public IReadOnlyCollection<IAuditableEvent> AuditableEvent => _auditableEvent.AsReadOnly();

        public void AddDomainEvent(IAuditableEvent domainEvent) => _auditableEvent.Add(domainEvent);
        public void ClearDomainEvents() => _auditableEvent.Clear();
    }
}
