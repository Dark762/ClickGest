using ClickGest.Application.Features.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;
using System.Text;
namespace ClickGest.API.Controllers;

[ApiController, AllowAnonymous, Route("api/registration"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RegistrationController(IProgressiveRegistration registration) : ControllerBase
{
    private static bool ValidEmail(string? v) => !string.IsNullOrWhiteSpace(v) && v.Trim().Length <= 150 && new EmailAddressAttribute().IsValid(v.Trim());
    private static bool ValidPassword(string? v) => v is { Length: >= 8 } && Encoding.UTF8.GetByteCount(v) <= 72 && !string.IsNullOrWhiteSpace(v);
    private static bool ValidToken(string? v) => v is { Length: 64 } && v.All(Uri.IsHexDigit);
    private string? Token()
    {
        var header = Request.Headers.Authorization.ToString(); const string prefix = "Onboarding ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var token = header[prefix.Length..]; return ValidToken(token) ? token : null;
    }
    [HttpPost("start"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Start(RegistrationStart request)
    {
        if (!ValidEmail(request.Email) || !ValidPassword(request.Password)) return BadRequest();
        await registration.RequestAsync(request.Email, request.Password); return Accepted();
    }
    [HttpPost("verify"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Verify(RegistrationVerify request)
    {
        if (!ValidEmail(request.Email) || !ValidPassword(request.Password) || !ValidToken(request.Token)) return BadRequest();
        return await registration.VerifyAsync(request.Email, request.Password, request.Token) ? NoContent() : BadRequest();
    }
    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        if (Token() is not { } token) return Unauthorized();
        var profile = await registration.GetProfileAsync(token); return profile is null ? Unauthorized() : Ok(profile);
    }
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile(ProfileUpdate request)
    {
        if (Token() is not { } token) return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length > 100) return BadRequest();
        return await registration.SaveProfileAsync(token, request.FullName.Trim()) ? NoContent() : Unauthorized();
    }
    [HttpGet("catalog")]
    public async Task<IActionResult> Catalog()
    {
        if (Token() is not { } token || await registration.GetProfileAsync(token) is null) return Unauthorized();
        return Ok(await registration.GetCatalogAsync());
    }
    [HttpPost("business"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Business(BusinessSetup request)
    {
        if (Token() is not { } token) return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 150 ||
          string.IsNullOrWhiteSpace(request.DocumentNumber) || request.DocumentNumber.Trim().Length > 20 ||
          string.IsNullOrWhiteSpace(request.DocumentTypeId) || request.DocumentTypeId.Length > 10 ||
          request.CountryId is not { Length: 2 } || request.LegalName?.Trim().Length > 150) return BadRequest();
        var normalized = request with { Name = request.Name.Trim(), LegalName = string.IsNullOrWhiteSpace(request.LegalName) ? null : request.LegalName.Trim(), DocumentTypeId = request.DocumentTypeId.Trim().ToUpperInvariant(), CountryId = request.CountryId.ToUpperInvariant() };
        return (await registration.CreateBusinessAsync(token, normalized)) switch
        {
            BusinessSetupResult.Created => StatusCode(201),
            BusinessSetupResult.Unauthorized => Unauthorized(),
            BusinessSetupResult.Conflict => Conflict(),
            _ => BadRequest()
        };
    }
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Token() is not { } token) return Unauthorized();
        await registration.RevokeAsync(token); return NoContent();
    }
}
