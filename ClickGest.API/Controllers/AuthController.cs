using ClickGest.Application.Features.Auth;
using ClickGest.Application.Features.Accounts;
using ClickGest.Application.Features.Auth.Login;
using ClickGest.Application.Features.Auth.Logout;
using ClickGest.Application.Features.Auth.Me;
using ClickGest.Application.Features.Auth.Refresh;
using ClickGest.Domain.Errors;
using ClickGest.Shared.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClickGest.API.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public sealed class AuthController : ControllerBase
    {
        private readonly IMediator _mediator;

        public AuthController(IMediator mediator)
        {
            _mediator = mediator;
        }

        public sealed record LoginRequest(string Email, string Password, Guid? TenantId = null, bool CompanyAccess = false, string? ClientPlatform = null, string? ClientOs = null, string? ClientBrowser = null);

        public sealed record RefreshRequest(string RefreshToken);

        [HttpPost("login")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [AllowAnonymous]
        [EnableRateLimiting("sensitive")]
        [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> Login([FromBody] LoginRequest request, [FromServices] IProgressiveRegistration registration)
        {
            var command = new LoginCommand(
                request.Email,
                request.Password,
                request.TenantId,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(), request.CompanyAccess, request.ClientPlatform, request.ClientOs, request.ClientBrowser);

            Result<LoginResponse> result = await _mediator.Send(command);
            if (result.IsFailure) return AuthFailure(result.Error);
            var reply = result.Value!;
            if (reply.RequiresOnboarding)
            {
                var token = await registration.IssueSessionAsync(reply.User.Id, request.Password);
                if (token is null) return AuthFailure(AuthErrors.InvalidCredentials);
                return Ok(reply with { OnboardingToken = token });
            }
            return Ok(reply);
        }

        [HttpPost("refresh")]
        [AllowAnonymous]
        [EnableRateLimiting("sensitive")]
        [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)
        {
            Result<LoginResponse> result =
                await _mediator.Send(new RefreshTokenCommand(request.RefreshToken));

            return result.IsSuccess ? Ok(result.Value) : AuthFailure(result.Error);
        }

        [HttpPost("logout")]
        [Authorize]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Logout()
        {
            Result<bool> result = await _mediator.Send(new LogoutCommand());

            if (result.IsFailure)
            {
                return AuthFailure(result.Error);
            }

            return NoContent();
        }

        [HttpGet("me")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        [Authorize]
        [ProducesResponseType(typeof(MeResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Me()
        {
            Result<MeResponse> result = await _mediator.Send(new GetMeQuery());
            return result.IsSuccess ? Ok(result.Value) : AuthFailure(result.Error);
        }

        private IActionResult AuthFailure(Error error)
        {
            if (error.Code is "Auth.InvalidCredentials" or "Auth.InvalidRefreshToken")
            {
                return Unauthorized(Problem(error, StatusCodes.Status401Unauthorized, "No autenticado"));
            }

            if (error.Code == TenantErrors.NotResolved.Code)
            {
                return Unauthorized(Problem(error, StatusCodes.Status401Unauthorized, "No autenticado"));
            }

            if (error.Type == ErrorType.Failure)
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    Problem(error, StatusCodes.Status403Forbidden, "Acceso denegado"));
            }

            return BadRequest(Problem(error, StatusCodes.Status400BadRequest, "Solicitud no valida"));
        }

        private ProblemDetails Problem(Error error, int status, string title) =>
            new()
            {
                Status = status,
                Title = title,
                Detail = error.Message,
                Instance = HttpContext.Request.Path,
                Extensions = { ["code"] = error.Code }
            };
    }
}
