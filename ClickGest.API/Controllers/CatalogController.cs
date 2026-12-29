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
    [HttpGet("template")]
    public IActionResult Template()=>File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(ImportCsvDialect.ExcelTemplate(CatalogCsv.Header))).ToArray(),"text/csv; charset=utf-8","clickgest-plantilla-productos.csv");
    [HttpGet("template.xlsx"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> ExcelTemplate()
    {
        var page=await catalog.ListAsync(tenant.TenantId,"","all",0,1);
        var categories=page.Categories.Where(x=>x.IsActive).Select(x=>x.Name);
        return File(ImportWorkbook.Template(CatalogCsv.Header,true,categories),ImportWorkbook.Mime,"clickgest-plantilla-productos.xlsx");
    }
    [HttpPost("import/workbook"),Authorize(Policy=PermissionCodes.CatalogManage),RequestSizeLimit(1024*1024)]
    public IActionResult Workbook(ImportWorkbookRequest input)
    {
        try{return Ok(new {Csv=ImportWorkbook.ToCsv(input.Workbook,CatalogCsv.Header)});}
        catch(InvalidDataException ex){return BadRequest(new ProblemDetails{Title=ex.Message});}
    }
    [HttpGet("export/preview")]
    public async Task<IActionResult> ExportPreview(string? search=null,string state="all",string category="all")
    {
        if(!ExportFilter(search,state,category,out var categoryId))return BadRequest();
        return Ok(await catalog.ExportPreviewAsync(tenant.TenantId,search?.Trim()??"",state,categoryId,category=="none"));
    }
    [HttpPost("export/download"),RequestSizeLimit(512*1024)]
    public async Task<IActionResult> ExportDownload(CatalogExportRequest input)
    {
        var ids=input.Ids;
        if(!ExportFilter(input.Search,input.State,input.Category,out var categoryId)||
            input.Format is not ("xlsx" or "csv")||input.PreviewHash?.Length!=64||
            ids is null||ids.Length is <1 or >CatalogExportPreview.Limit||ids.Any(x=>x==Guid.Empty)||ids.Distinct().Count()!=ids.Length)
            return BadRequest(new ProblemDetails{Title="Selecciona los productos y revisa los filtros."});
        var preview=await catalog.ExportPreviewAsync(tenant.TenantId,input.Search?.Trim()??"",input.State!,categoryId,input.Category=="none");
        if(preview.TooMany||preview.Hash!=input.PreviewHash)
            return Conflict(new ProblemDetails{Title="El catálogo ha cambiado. Actualiza la vista previa antes de exportar."});
        var selection=ids.ToHashSet();
        var rows=preview.Products.Where(x=>selection.Contains(x.Id)).ToArray();
        if(rows.Length!=ids.Length)return BadRequest(new ProblemDetails{Title="La selección no corresponde a la vista previa."});
        return input.Format=="xlsx"?File(CatalogReport.Excel(rows),ImportWorkbook.Mime,"clickgest-catalogo.xlsx"):
            File(CatalogReport.Csv(rows),"text/csv; charset=utf-8","clickgest-catalogo.csv");
    }
    private static bool ExportFilter(string? search,string? state,string? category,out Guid? categoryId)
    {
        categoryId=null;
        if((search?.Length??0)>200||state is not ("all" or "active" or "archived"))return false;
        if(category is "all" or "none")return true;
        if(!Guid.TryParse(category,out var id)||id==Guid.Empty)return false;
        categoryId=id;return true;
    }
    [HttpGet("export")]
    public async Task<IActionResult> Export(string? search=null,string state="all")
    {
        if(state is not ("all" or "active" or "archived")||(search?.Length??0)>200)return BadRequest();
        var csv=await catalog.ExportAsync(tenant.TenantId,search?.Trim()??"",state);
        return csv is null?BadRequest(new ProblemDetails{Title="Más de 5000 productos. Reduce la búsqueda o el filtro."}):File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray(),"text/csv; charset=utf-8","clickgest-productos.csv");
    }
    [HttpPost("import/preview"),Authorize(Policy=PermissionCodes.CatalogManage),RequestSizeLimit(4*1024*1024)]
    public async Task<IActionResult> Preview(CatalogImportRequest input)
    {
        var preview=await catalog.PreviewImportAsync(tenant.TenantId,tenant.UserId,input.Csv);
        return preview is null?Forbid():Ok(preview);
    }
    [HttpPost("import/confirm"),Authorize(Policy=PermissionCodes.CatalogManage),RequestSizeLimit(4*1024*1024)]
    public async Task<IActionResult> Confirm(CatalogImportRequest input)
    {
        var result=await catalog.ConfirmImportAsync(tenant.TenantId,tenant.UserId,input);
        return result is null?Forbid():result.Created==0?Conflict(result):Ok(result);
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

    [HttpGet("products/{productId:guid}/presentations")]
    public async Task<IActionResult> Presentations(Guid productId)
    {
        var result=await catalog.ListPresentationsAsync(tenant.TenantId,productId);
        return result is null ? NotFound() : Ok(result);
    }
    [HttpPost("products/{productId:guid}/presentations"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> CreatePresentation(Guid productId,PresentationInput input) =>
        Result(await catalog.SavePresentationAsync(tenant.TenantId,tenant.UserId,productId,null,input),true);
    [HttpPut("products/{productId:guid}/presentations/{id:guid}"),Authorize(Policy=PermissionCodes.CatalogManage)]
    public async Task<IActionResult> UpdatePresentation(Guid productId,Guid id,PresentationInput input) =>
        Result(await catalog.SavePresentationAsync(tenant.TenantId,tenant.UserId,productId,id,input),false);

    private IActionResult Result(CatalogResult result,bool created) => result.Issue switch
    {
        CatalogIssue.None => created ? StatusCode(201,new { Id=result.Id }) : NoContent(),
        CatalogIssue.NotFound => NotFound(),
        CatalogIssue.Unavailable => StatusCode(403,new ProblemDetails { Title="No se puede gestionar el catálogo con el acceso o plan actual." }),
        CatalogIssue.Invalid => BadRequest(new ProblemDetails { Title="Completa el nombre, unidad, precio e impuesto válidos (0–100 %, hasta dos decimales). La referencia (SKU) es opcional, con un máximo de 50 caracteres." }),
        CatalogIssue.InvalidCategory => BadRequest(new ProblemDetails { Title="Selecciona una categoría disponible de esta empresa." }),
        CatalogIssue.Capacity => Conflict(new ProblemDetails { Title="Has alcanzado el límite de productos de tu plan. Los archivados también cuentan." }),
        CatalogIssue.Duplicate => Conflict(new ProblemDetails { Title="Ya existe ese SKU, código de barras o nombre dentro de su ámbito." }),
        CatalogIssue.InvalidPresentation => BadRequest(new ProblemDetails { Title="Completa la presentación con equivalencia positiva válida para la unidad base (entera o hasta tres decimales), unidad, precio válido y código de barras opcional." }),
        CatalogIssue.ProductInactive => Conflict(new ProblemDetails { Title="El producto debe estar activo y tener unidad base para habilitar presentaciones." }),
        CatalogIssue.PresentationLimit => Conflict(new ProblemDetails { Title="Se ha alcanzado el límite de 100 presentaciones por producto." }),
        CatalogIssue.UnitInUse => Conflict(new ProblemDetails { Title="No se puede cambiar la unidad base de un producto con presentaciones, inventario o pedidos registrados." }),
        CatalogIssue.CategoryInUse => Conflict(new ProblemDetails { Title="La categoría contiene productos activos. Reasígnalos o archívalos antes." }),
        _ => Conflict(new ProblemDetails { Title="Los datos han cambiado. Actualiza el catálogo antes de volver a guardar." })
    };
}
