using ClickGest.Application.Features.Tenants.Queries;
using ClickGest.Domain.Errors;
using ClickGest.Shared.Results;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers
{
    /// <summary>
    /// Tenant-scoped reads. The tenant is always the one resolved in
    /// <see cref="Authentication.TenantContext"/>; any tenant id supplied by the client is
    /// ignored.
    /// </summary>
    [ApiController]
    [Route("api/tenant")]
    [Authorize(Policy = ClickGest.Domain.Constants.PermissionCodes.RolesRead)]
    public sealed class TenantController : ControllerBase
    {
        private readonly IMediator _mediator;

        public TenantController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpGet("roles")]
        [ProducesResponseType(typeof(IReadOnlyList<TenantRoleDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> GetRoles()
        {
            Result<IReadOnlyList<TenantRoleDto>> result =
                await _mediator.Send(new GetTenantRolesQuery());

            return result.IsSuccess ? Ok(result.Value) : Failure(result.Error);
        }

        [HttpGet("roles/{id:guid}")]
        [ProducesResponseType(typeof(TenantRoleDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetRole(Guid id)
        {
            Result<TenantRoleDto> result = await _mediator.Send(new GetTenantRoleQuery(id));
            return result.IsSuccess ? Ok(result.Value) : Failure(result.Error);
        }

        private IActionResult Failure(Error error)
        {
            if (error.Code == TenantErrors.NotResolved.Code)
            {
                return Unauthorized(Problem(error, StatusCodes.Status401Unauthorized));
            }

            if (error.Type == ErrorType.NotFound)
            {
                return NotFound(Problem(error, StatusCodes.Status404NotFound));
            }

            return BadRequest(Problem(error, StatusCodes.Status400BadRequest));
        }

        private ProblemDetails Problem(Error error, int status) =>
            new()
            {
                Status = status,
                Title = status == StatusCodes.Status404NotFound ? "Recurso no encontrado" : "Solicitud no valida",
                Detail = error.Message,
                Instance = HttpContext.Request.Path,
                Extensions = { ["code"] = error.Code }
            };
    }
}
