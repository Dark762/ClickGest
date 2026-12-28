using ClickGest.Application.Common;
using ClickGest.Application.Features.Parties;
using ClickGest.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers;

[ApiController]
[Route("api/tenant/parties")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class PartiesController(ITenantContext tenant,IPartyStore store):ControllerBase
{
    [HttpGet("clients"),Authorize(Policy=PermissionCodes.ClientsRead)]
    public Task<IActionResult> Clients(string? search=null,string state="all",int offset=0,int limit=25)=>List(PartyKind.Clients,search,state,offset,limit);
    [HttpGet("suppliers"),Authorize(Policy=PermissionCodes.SuppliersRead)]
    public Task<IActionResult> Suppliers(string? search=null,string state="all",int offset=0,int limit=25)=>List(PartyKind.Suppliers,search,state,offset,limit);
    [HttpPost("clients"),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.ClientsManage)]
    public Task<IActionResult> CreateClient(PartyInput input)=>Save(PartyKind.Clients,null,input);
    [HttpPut("clients/{id:guid}"),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.ClientsManage)]
    public Task<IActionResult> UpdateClient(Guid id,PartyInput input)=>Save(PartyKind.Clients,id,input);
    [HttpPost("suppliers"),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.SuppliersManage)]
    public Task<IActionResult> CreateSupplier(PartyInput input)=>Save(PartyKind.Suppliers,null,input);
    [HttpPut("suppliers/{id:guid}"),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.SuppliersManage)]
    public Task<IActionResult> UpdateSupplier(Guid id,PartyInput input)=>Save(PartyKind.Suppliers,id,input);
    [HttpGet("clients/template.xlsx"),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.ClientsManage)]
    public Task<IActionResult> ClientTemplate()=>ExcelTemplate(PartyKind.Clients,"clickgest-plantilla-clientes.xlsx");
    [HttpGet("suppliers/template.xlsx"),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.SuppliersManage)]
    public Task<IActionResult> SupplierTemplate()=>ExcelTemplate(PartyKind.Suppliers,"clickgest-plantilla-proveedores.xlsx");
    private async Task<IActionResult> ExcelTemplate(PartyKind kind,string filename)
    {
        var page=await store.ListAsync(kind,tenant.TenantId,"","all",0,1);
        return File(ImportWorkbook.Template(PartyCsv.Header,false,page.DocumentTypes.Select(x=>PartyCsv.DocumentLabel(x,page.DocumentTypes))),ImportWorkbook.Mime,filename);
    }
    [HttpPost("clients/import/workbook"),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.ClientsManage),RequestSizeLimit(1024*1024)]
    public IActionResult ClientWorkbook(ImportWorkbookRequest input)=>Workbook(input);
    [HttpPost("suppliers/import/workbook"),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.SuppliersManage),RequestSizeLimit(1024*1024)]
    public IActionResult SupplierWorkbook(ImportWorkbookRequest input)=>Workbook(input);
    private IActionResult Workbook(ImportWorkbookRequest input)
    {
        try{return Ok(new {Csv=ImportWorkbook.ToCsv(input.Workbook,PartyCsv.Header)});}
        catch(InvalidDataException ex){return BadRequest(new ProblemDetails{Title=ex.Message});}
    }
    [HttpPost("clients/import/preview"),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.ClientsManage),RequestSizeLimit(4*1024*1024)]
    public Task<IActionResult> PreviewClients(PartyImportRequest input)=>Preview(PartyKind.Clients,input);
    [HttpPost("clients/import/confirm"),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.ClientsManage),RequestSizeLimit(4*1024*1024)]
    public Task<IActionResult> ConfirmClients(PartyImportRequest input)=>Confirm(PartyKind.Clients,input);
    [HttpPost("suppliers/import/preview"),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.SuppliersManage),RequestSizeLimit(4*1024*1024)]
    public Task<IActionResult> PreviewSuppliers(PartyImportRequest input)=>Preview(PartyKind.Suppliers,input);
    [HttpPost("suppliers/import/confirm"),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.SuppliersManage),RequestSizeLimit(4*1024*1024)]
    public Task<IActionResult> ConfirmSuppliers(PartyImportRequest input)=>Confirm(PartyKind.Suppliers,input);
    private async Task<IActionResult> Preview(PartyKind kind,PartyImportRequest input)
    {
        var preview=await store.PreviewAsync(kind,tenant.TenantId,tenant.UserId,input.Csv);
        return preview is null?Forbid():Ok(preview);
    }
    private async Task<IActionResult> Confirm(PartyKind kind,PartyImportRequest input)
    {
        var result=await store.ConfirmAsync(kind,tenant.TenantId,tenant.UserId,input);
        return result is null?Forbid():result.Created==0?Conflict(result):Ok(result);
    }
    private async Task<IActionResult> List(PartyKind kind,string? search,string state,int offset,int limit)
    {
        if(offset<0||offset>1000000||limit<1||limit>100||state is not ("all" or "active" or "archived")||(search?.Length??0)>200)return BadRequest();
        return Ok(await store.ListAsync(kind,tenant.TenantId,search?.Trim()??"",state,offset,limit));
    }
    private async Task<IActionResult> Save(PartyKind kind,Guid? id,PartyInput input)
    {
        var result=await store.SaveAsync(kind,tenant.TenantId,tenant.UserId,id,input);
        return result.Issue switch
        {
            PartyIssue.None=>id.HasValue?NoContent():StatusCode(201,new {result.Id}),
            PartyIssue.NotFound=>NotFound(),
            PartyIssue.Unavailable=>Forbid(),
            PartyIssue.Invalid=>BadRequest(new ProblemDetails{Title="Revisa el nombre, documento y datos de contacto."}),
            PartyIssue.Duplicate=>Conflict(new ProblemDetails{Title="Ya existe un registro con ese documento en esta empresa."}),
            _=>Conflict(new ProblemDetails{Title="Los datos han cambiado. Actualiza antes de guardar."})
        };
    }
}
