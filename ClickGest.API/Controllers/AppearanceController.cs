using ClickGest.Application.Common;
using ClickGest.Application.Features.Preferences;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers;

[ApiController, Authorize, Route("api/me/appearance")]
public sealed class AppearanceController(ITenantContext tenant, IUserAppearanceStore store) : ControllerBase
{
    public sealed record AppearanceResponse(string? Mode);
    public sealed record AppearanceRequest(string Mode);

    [HttpGet("{platform}")]
    public async Task<IActionResult> Get(string platform)
    {
        if (!tenant.IsResolved && !tenant.IsPlatformSession && !tenant.IsBillingOnly) return Unauthorized();
        if (!ValidPlatform(platform)) return BadRequest();
        return Ok(new AppearanceResponse(await store.GetAsync(tenant.IsPlatformSession ? null : tenant.TenantId, tenant.UserId, platform)));
    }

    [HttpPut("{platform}")]
    public async Task<IActionResult> Put(string platform, AppearanceRequest request)
    {
        if (!tenant.IsResolved && !tenant.IsPlatformSession && !tenant.IsBillingOnly) return Unauthorized();
        if (!ValidPlatform(platform) || request.Mode is not ("light" or "dark" or "system")) return BadRequest();
        await store.SaveAsync(tenant.IsPlatformSession ? null : tenant.TenantId, tenant.UserId, platform, request.Mode);
        return NoContent();
    }

    private static bool ValidPlatform(string platform) => platform is "web" or "mobile" or "desktop";
}
