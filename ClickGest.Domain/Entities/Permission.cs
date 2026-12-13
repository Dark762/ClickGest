using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Entities
{
    public class Permission : Entity
    {
        public string Code { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
