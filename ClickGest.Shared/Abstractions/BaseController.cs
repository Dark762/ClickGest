using ClickGest.Shared.Results;
using Microsoft.AspNetCore.Mvc;


namespace ClickGest.Shared.Abstractions
{

    public  class BaseController : ControllerBase
    {

        protected IActionResult HandleResult<T>(Result<T> result)
        {
            if (result.IsSuccess)
            {
                return result.Value is null ? Ok() : Ok(result.Value);
            }

            return result.Error.Type switch
            {
                ErrorType.Validation => BadRequest(result.Error),
                ErrorType.NotFound => NotFound(result.Error),
                ErrorType.Conflict => Conflict(result.Error),
                _ => BadRequest(result.Error)
            };
        }
    }
}
