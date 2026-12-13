using ClickGest.Application.Features.Customers.Commands;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Results;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CustomersController : BaseController
    {
        private readonly IMediator _mediator;

        public CustomersController(IMediator mediator) => _mediator = mediator;

        [Tags(["Customer"])]
        [HttpPost]
        [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        public async Task<IActionResult> Create([FromBody] CreateCustomerCommand command)
        {
            Result<Guid> result = await _mediator.Send(command);

            if (result.IsFailure)
                return HandleResult(result);


            return CreatedAtAction(
                nameof(GetById),
                new { id = result.Value },
                result.Value);
        }

        [Tags(["Customer"])]
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            // Supongamos que tienes una Query para esto
            // var query = new GetCustomerByIdQuery(id);
            // var result = await _mediator.Send(query);
            // return HandleResult(result);

            return Ok(); // Temporal
        }
    }
}
