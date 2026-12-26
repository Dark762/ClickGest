using System.ComponentModel.DataAnnotations;
using System.Text;
using ClickGest.Application.Features.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClickGest.API.Controllers;

[ApiController, AllowAnonymous, EnableRateLimiting("sensitive"), Route("api/account")]
public sealed class AccountController(IAccountRecovery recovery) : ControllerBase
{
    [HttpPost("verification/request")]
    public Task<IActionResult> RequestVerification(AccountEmailRequest request) => RequestCode(request, "verify");
    [HttpPost("recovery/request")]
    public Task<IActionResult> RequestRecovery(AccountEmailRequest request) => RequestCode(request, "reset");
    private async Task<IActionResult> RequestCode(AccountEmailRequest request, string purpose)
    {
        if (!string.IsNullOrWhiteSpace(request.Email) && request.Email.Length <= 150 && new EmailAddressAttribute().IsValid(request.Email))
            await recovery.RequestAsync(request.Email, purpose);
        // Account existence and SMTP availability are never returned.
        return Accepted();
    }
    [HttpPost("verification/confirm")]
    public async Task<IActionResult> Verify(AccountVerificationRequest request) =>
        ValidToken(request.Token) && await recovery.RedeemAsync(request.Token, "verify") ? NoContent() : BadRequest();
    [HttpPost("recovery/confirm")]
    public async Task<IActionResult> Reset(AccountResetRequest request) =>
        ValidToken(request.Token) && !string.IsNullOrWhiteSpace(request.NewPassword) && request.NewPassword.Length >= 8 &&
        Encoding.UTF8.GetByteCount(request.NewPassword) <= 72 && await recovery.RedeemAsync(request.Token, "reset", request.NewPassword) ? NoContent() : BadRequest();
    private static bool ValidToken(string token) => token is { Length: 64 } && token.All(Uri.IsHexDigit);
}
