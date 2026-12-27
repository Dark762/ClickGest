using ClickGest.Application.Common;
using ClickGest.Application.Features.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Text;

namespace ClickGest.API.Controllers;

[ApiController, Authorize, Route("api/me"), ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class MyAccountController(ITenantContext context, IMyAccountStore store, IProgressiveRegistration registration) : ControllerBase
{
    [HttpPut("profile")]
    public async Task<IActionResult> Profile(ProfileUpdate request)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length>100) return BadRequest();
        return await store.UpdateNameAsync(context.UserId,request.FullName.Trim()) ? NoContent() : Unauthorized();
    }
    [HttpPost("password"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Password(ChangeMyPassword request)
    {
        if (string.IsNullOrWhiteSpace(request.CurrentPassword) || Encoding.UTF8.GetByteCount(request.CurrentPassword)>72 ||
            string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length<8 || Encoding.UTF8.GetByteCount(request.NewPassword)>72) return BadRequest();
        return await store.ChangePasswordAsync(context.UserId,request) ? NoContent() : BadRequest(new { code="invalid_current_password" });
    }
    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions() => Ok(await store.GetSessionsAsync(context.UserId, context.SessionId));
    [HttpDelete("sessions/others")]
    public async Task<IActionResult> RevokeOthers() => Ok(new { count = await store.RevokeOtherSessionsAsync(context.UserId,context.SessionId) });
    [HttpDelete("sessions/{id:guid}")]
    public async Task<IActionResult> Revoke(Guid id) =>
        await store.RevokeSessionAsync(context.UserId,id) ? NoContent() : NotFound();
    [HttpGet("companies")]
    public async Task<IActionResult> Companies() => Ok(await store.GetCompaniesAsync(context.UserId));
    [HttpGet("companies/current")]
    public async Task<IActionResult> CurrentCompany()
    {
        if(!context.IsResolved||context.IsPlatformSession||context.IsBillingOnly)return Forbid();
        var company=await store.GetCompanyAsync(context.UserId,context.TenantId);
        return company is null?Forbid():Ok(company);
    }
    [HttpPut("companies/current")]
    public async Task<IActionResult> UpdateCompany(CompanyDetailsUpdate request)
    {
        if(!context.IsResolved||context.IsPlatformSession||context.IsBillingOnly)return Forbid();
        if(string.IsNullOrWhiteSpace(request.Name)||request.Name.Trim().Length>150||
            request.LegalName?.Trim().Length>150||request.Address?.Trim().Length>255||request.PostalCode?.Trim().Length>10)return BadRequest();
        static string? Clean(string? value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
        return await store.UpdateCompanyAsync(context.UserId,context.TenantId,request with {
            Name=request.Name.Trim(),LegalName=Clean(request.LegalName),Address=Clean(request.Address),PostalCode=Clean(request.PostalCode)
        })?NoContent():Forbid();
    }
    [HttpGet("companies/catalog")]
    public async Task<IActionResult> Catalog() => Ok(await registration.GetCatalogAsync());
    [HttpPost("companies"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Create(BusinessSetup request)
    {
        if (!context.IsResolved || context.IsPlatformSession || context.IsBillingOnly) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length>150 ||
            string.IsNullOrWhiteSpace(request.DocumentNumber) || request.DocumentNumber.Trim().Length>20 ||
            string.IsNullOrWhiteSpace(request.DocumentTypeId) || request.DocumentTypeId.Trim().Length>10 ||
            request.CountryId is not { Length:2 } || request.LegalName?.Trim().Length>150) return BadRequest();
        var result=await store.CreateCompanyAsync(context.UserId,context.TenantId,request with {
            Name=request.Name.Trim(), DocumentTypeId=request.DocumentTypeId.Trim().ToUpperInvariant(),
            CountryId=request.CountryId.ToUpperInvariant(), LegalName=string.IsNullOrWhiteSpace(request.LegalName)?null:request.LegalName.Trim()
        });
        return result.Code switch {
            "created" => StatusCode(201,result),
            "forbidden" => Forbid(),
            "invalid_catalog" => BadRequest(result),
            _ => Conflict(result)
        };
    }
}
