namespace ClickGest.Application.Features.Preferences;

public interface IUserAppearanceStore
{
    Task<string?> GetAsync(Guid? tenantId, Guid userId, string platform);
    Task SaveAsync(Guid? tenantId, Guid userId, string platform, string mode);
}
