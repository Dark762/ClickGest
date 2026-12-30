namespace ClickGest.Domain.Entities
{
    public class TenantUser
    {
        public Guid TenantId { get; set; }
        public Guid UserId { get; set; }
        public Guid? RoleId { get; set; }
        public DateTimeOffset JoinedAt { get; set; }

        public User? User { get; set; }
        public Role? Role { get; set; }
    }
}
