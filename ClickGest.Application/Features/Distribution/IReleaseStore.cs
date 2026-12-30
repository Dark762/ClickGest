using ClickGest.Shared.Distribution;

namespace ClickGest.Application.Features.Distribution;

public interface IReleaseStore
{
    Task<ReleaseInfo?> LatestAsync(string platform, string channel);
    Task<ReleaseOverview> OverviewAsync(string platform, string channel, int offset, int limit);
    Task<bool> PublishAsync(PublishRelease request, Guid actor, Guid session);
    Task ObserveAsync(ClientVersionReport report, Guid actor);
}
