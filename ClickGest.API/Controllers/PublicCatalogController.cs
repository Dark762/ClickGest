using ClickGest.Application.Features.Administration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/public/plans")]
public sealed class PublicCatalogController(IAdministrationStore store) : ControllerBase
{
    [HttpGet("/api/public/connectivity")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Connectivity() => NoContent();

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Plans() => Ok(await store.GetPublicPlansAsync());
}
