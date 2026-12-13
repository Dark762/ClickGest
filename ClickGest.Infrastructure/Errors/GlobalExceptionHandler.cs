using ClickGest.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace ClickGest.Infrastructure.Errors
{
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> _logger;

        public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
        {
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {

            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

            _logger.LogError(exception, "Error crítico. TraceId: {TraceId}, Mensaje: {Message}",
                traceId, exception.Message);



            
            var (statusCode, title) = exception switch
            {
                NotFoundException => (StatusCodes.Status404NotFound, "Recurso no encontrado"),
                UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "No autorizado"),
                _ => (StatusCodes.Status500InternalServerError, "Error interno del servidor")
            };

            var problemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = exception.Message,
                Instance = httpContext.Request.Path,
                Extensions = { ["traceId"] = traceId }
            };


            //if (exception is FluentValidation.ValidationException validationException)
            //{
            //    httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            //    var errors = validationException.Errors
            //        .GroupBy(x => x.PropertyName)
            //        .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).ToArray());

            //    var problemDetailContext = new ProblemDetailsContext
            //    {
            //        HttpContext = httpContext,
            //        ProblemDetails = {
            //            Title = "Error de validación",
            //            Detail = "Uno o más campos tienen errores.",
            //            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.1",
            //            Extensions = { ["errors"] = errors }
            //        }
            //    };

            //    await httpContext.Response.WriteAsJsonAsync(problemDetailContext, cancellationToken);

            //    return true;
            //}


            httpContext.Response.StatusCode = statusCode;

            await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);

            return true;
        }
    }
}
