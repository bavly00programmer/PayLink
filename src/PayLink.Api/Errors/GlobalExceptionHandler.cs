using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace PayLink.Api.Errors;

public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title) = exception switch
        {
            ArgumentException => (StatusCodes.Status400BadRequest, "Invalid request."),
            KeyNotFoundException => (StatusCodes.Status404NotFound, "Resource not found."),
            InvalidOperationException => (StatusCodes.Status409Conflict, "The requested operation conflicts with the current state."),
            DbUpdateException => (StatusCodes.Status409Conflict, "The requested data conflicts with an existing record."),
            UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "Access denied."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
        };

        if (statusCode >= 500)
            logger.LogError(exception, "Unhandled exception for {Path}", httpContext.Request.Path);
        else
            logger.LogWarning(exception, "Request rejected for {Path}", httpContext.Request.Path);

        httpContext.Response.StatusCode = statusCode;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = statusCode >= 500 ? null : exception.Message
            }
        });
    }
}
