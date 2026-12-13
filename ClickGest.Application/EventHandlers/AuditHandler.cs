using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using MediatR;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace ClickGest.Application.EventHandlers
{
    public class AuditHandler : INotificationHandler<IAuditableEvent>
    {
        private readonly IAuditLogRepository _auditRepo;

        public AuditHandler(IAuditLogRepository auditRepo) => _auditRepo = auditRepo;

        public async Task Handle(IAuditableEvent notification, CancellationToken cancellationToken)
        {
            var log = AuditLog.Create(
            notification.TenantId, 
            notification.UserId,
            notification.ActionId,
            notification.EntityName,
            notification.EntityId,
            notification.OldValues != null ? JsonSerializer.Serialize(notification.OldValues) : null,
            notification.NewValues != null ? JsonSerializer.Serialize(notification.NewValues) : null
        );

            await _auditRepo.SaveAsync(log);
        }
    }
}
