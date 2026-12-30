using ClickGest.Application.Common;
using ClickGest.Application.Features.Distribution;
using ClickGest.Shared.Distribution;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers;

[ApiController, Authorize]
[Route("api/client-releases")]
public sealed class ReleaseController(IReleaseStore store, ITenantContext tenant, IConfiguration configuration) : ControllerBase
{
    // Reports are advisory and self-declared; identity is always resolved by the API.
    [HttpPost("check")]
    public async Task<IActionResult> Check(ClientVersionReport report)
    {
        var version = ReleasePolicy.Normalize(report.Version);
        if (!ReleasePolicy.ValidTarget(report.Platform,report.Channel) || version is null) return BadRequest();
        if (tenant.UserId == Guid.Empty || (!tenant.IsResolved && !tenant.IsPlatformSession) || tenant.IsBillingOnly) return Forbid();
        await store.ObserveAsync(report with { Version=version },tenant.UserId);
        var latest=await store.LatestAsync(report.Platform,report.Channel) ?? new ReleaseInfo();
        // Deployment-level emergency switch; never force an unverified distribution.
        if (!configuration.GetValue<bool>("ClientReleases:EnforceMinimum")) latest.MinimumVersion="0.0.0";
        return Ok(latest);
    }

    [HttpGet("overview"), Authorize(Policy="platform.admin")]
    public async Task<IActionResult> Overview([FromQuery] string platform="windows", [FromQuery] string channel="stable", [FromQuery] int offset=0,[FromQuery] int limit=25)
    {
        if (!ReleasePolicy.ValidTarget(platform,channel) || offset<0 || limit is <1 or >100) return BadRequest();
        return Ok(await store.OverviewAsync(platform,channel,offset,limit));
    }

    [HttpPost("publish"), Authorize(Policy="platform.admin")]
    public async Task<IActionResult> Publish(PublishRelease request)
    {
        if (!ReleasePolicy.ValidPublication(request)) return BadRequest(new ProblemDetails { Title="Versión, versión mínima o notas no válidas." });
        return await store.PublishAsync(request,tenant.UserId,tenant.SessionId) ? NoContent() :
            Conflict(new ProblemDetails { Title="La versión publicada debe ser superior a la última del mismo canal y plataforma." });
    }
}
