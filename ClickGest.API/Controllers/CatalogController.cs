using ClickGest.Application.Common;
using ClickGest.Application.Features.Catalog;
using ClickGest.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers;

[ApiController]
[Route("api/tenant/catalog")]
[Authorize(Policy=PermissionCodes.CatalogRead)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class CatalogController(ITenantContext tenant,ICatalogStore catalog) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(string? search=null,string state="all",int offset=0,int limit=25)
    {
        if(offset<0 || offset>1000000 || limit<1 || limit>100 || state is not ("all" or "active" or "archived") || (search?.Length??0)>200) return BadRequest();
        return Ok(await catalog.ListAsync(tenant.TenantId,search?.Trim()??"",state,offset,limit));
    }
    [HttpPost("categories"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> CreateCategory(CategoryInput input) =>
        Result(await catalog.SaveCategoryAsync(tenant.TenantId,tenant.UserId,null,input),true);
    [HttpPut("categories/{id:guid}"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> UpdateCategory(Guid id,CategoryInput input) =>
        Result(await catalog.SaveCategoryAsync(tenant.TenantId,tenant.UserId,id,input),false);
    [HttpPost("products"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> CreateProduct(ProductInput input) =>
        Result(await catalog.SaveProductAsync(tenant.TenantId,tenant.UserId,null,input),true);
    [HttpPut("products/{id:guid}"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> UpdateProduct(Guid id,ProductInput input) =>
        Result(await catalog.SaveProductAsync(tenant.TenantId,tenant.UserId,id,input),false);
    [HttpPut("products/{id:guid}/state"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> SetState(Guid id,CatalogStateInput input) =>
        Result(await catalog.SetProductStateAsync(tenant.TenantId,tenant.UserId,id,input),false);

    private IActionResult Result(CatalogResult result,bool created) => result.Issue switch
    {
        CatalogIssue.None => created ? StatusCode(201,new { Id=result.Id }) : NoContent(),
        CatalogIssue.NotFound => NotFound(),
        CatalogIssue.Unavailable => StatusCode(403,new ProblemDetails { Title="No se puede gestionar el catálogo con el acceso o plan actual." }),
        CatalogIssue.Invalid => BadRequest(new ProblemDetails { Title="Completa el nombre, unidad, precio e impuesto válidos (0–100 %, hasta dos decimales). La referencia (SKU) es opcional, con un máximo de 50 caracteres." }),
        CatalogIssue.InvalidCategory => BadRequest(new ProblemDetails { Title="Selecciona una categoría disponible de esta empresa." }),
        CatalogIssue.Capacity => Conflict(new ProblemDetails { Title="Has alcanzado el límite de productos de tu plan. Los archivados también cuentan." }),
        CatalogIssue.Duplicate => Conflict(new ProblemDetails { Title="Ya existe un producto con ese SKU o una categoría con ese nombre." }),
        CatalogIssue.CategoryInUse => Conflict(new ProblemDetails { Title="La categoría contiene productos activos. Reasígnalos o archívalos antes." }),
        _ => Conflict(new ProblemDetails { Title="Los datos han cambiado. Actualiza el catálogo antes de volver a guardar." })
    };
}
