using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Entities
{
    public class Role : Entity
    {
        public Guid TenantId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;

        // Propiedad de navegación para Dapper (Opcional)
        public List<Permission> Permissions { get; set; } = new();

        public static Role Create(Guid tenantId, string name, string? description = null)
        {
            return new Role
            {
                TenantId = tenantId,
                Name = name,
                Description = description,
                IsActive = true
            };
        }
    }
}
