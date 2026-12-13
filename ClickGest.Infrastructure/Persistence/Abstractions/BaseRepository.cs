using ClickGest.Shared.Abstractions;
using MediatR;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Infrastructure.Persistence.Abstractions
{
    public abstract class BaseRepository<T> where T : Entity
    {
        protected readonly IDbConnectionFactory _connectionFactory;
        private readonly IMediator _mediator;

        protected BaseRepository(IDbConnectionFactory connectionFactory, IMediator mediator)
        {
            _connectionFactory = connectionFactory;
            _mediator = mediator;
        }

        protected async Task CommitEventsAsync(T entity)
        {
            if (entity.AuditableEvent == null || !entity.AuditableEvent.Any()) return;

            foreach (var domainEvent in entity.AuditableEvent)
            {
                await _mediator.Publish(domainEvent);
            }

            entity.ClearDomainEvents();
        }

    }
}
