using Microsoft.AspNetCore.Mvc;
namespace ClickGest.API.Controllers;
// Retired: the old anonymous one-step endpoint bypassed email verification.
[Route("api/[controller]"), ApiController]
public sealed class CustomersController : ControllerBase
{
    [HttpPost] public IActionResult Create() => StatusCode(StatusCodes.Status410Gone);
}
