using ClickGest.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Npgsql;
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

            if (exception is ValidationException validationException)
            {
                var errors = validationException.Errors
                    .GroupBy(e => string.IsNullOrWhiteSpace(e.PropertyName) ? "request" : e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

                var validationProblem = new ValidationProblemDetails(errors)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Error de validación",
                    Detail = "Uno o más campos tienen errores.",
                    Instance = httpContext.Request.Path
                };

                validationProblem.Extensions["traceId"] = traceId;

                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsJsonAsync(validationProblem, cancellationToken);
                return true;
            }

            if (exception is PostgresException postgresException)
            {
                var (statusCode, title, detail) = postgresException.SqlState switch
                {
                    "23505" => (StatusCodes.Status409Conflict, "Conflicto de unicidad", "Ya existe un registro con los mismos datos."),
                    "23503" => (StatusCodes.Status409Conflict, "Referencia no válida", "La operación referencia datos inexistentes o relacionados."),
                    "23502" => (StatusCodes.Status400BadRequest, "Campo obligatorio", "Falta un dato obligatorio."),
                    "23514" => (StatusCodes.Status400BadRequest, "Restricción incumplida", "Los datos enviados no cumplen las restricciones."),
                    "40001" or "40P01" => (StatusCodes.Status409Conflict, "Conflicto de concurrencia", "La operación no pudo completarse por un conflicto de concurrencia. Reintente."),
                    _ => (StatusCodes.Status500InternalServerError, "Error de base de datos", "No se pudo completar la operación.")
                };

                var postgresProblem = new ProblemDetails
                {
                    Status = statusCode,
                    Title = title,
                    Detail = detail,
                    Instance = httpContext.Request.Path
                };

                postgresProblem.Extensions["traceId"] = traceId;

                httpContext.Response.StatusCode = statusCode;
                await httpContext.Response.WriteAsJsonAsync(postgresProblem, cancellationToken);
                return true;
            }

            var (finalStatus, finalTitle, finalDetail) = exception switch
            {
                NotFoundException => (StatusCodes.Status404NotFound, "Recurso no encontrado", exception.Message),
                UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "No autorizado", "No está autorizado para realizar esta operación."),
                _ => (StatusCodes.Status500InternalServerError, "Error interno del servidor", "Error interno del servidor.")
            };

            var problemDetails = new ProblemDetails
            {
                Status = finalStatus,
                Title = finalTitle,
                Detail = finalDetail,
                Instance = httpContext.Request.Path
            };

            problemDetails.Extensions["traceId"] = traceId;

            httpContext.Response.StatusCode = finalStatus;
            await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);

            return true;
        }
    }
}
