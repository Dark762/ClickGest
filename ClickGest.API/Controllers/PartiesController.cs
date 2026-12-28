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
