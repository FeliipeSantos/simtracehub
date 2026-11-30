using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SimTraceHub.Application.Common;

namespace SimTraceHub.Api.Hosting;

/// <summary>
/// Propagates X-Correlation-ID (generated when absent) to the response and to every log entry of the request,
/// so a desktop sync problem can be traced end to end.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string Header = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[Header].FirstOrDefault();
        var id = !string.IsNullOrWhiteSpace(incoming) && incoming.Length <= 64 && incoming.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')
            ? incoming
            : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = id;
        context.Response.Headers[Header] = id;
        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await next(context);
        }
    }
}

/// <summary>Maps application errors to RFC 7807 problem details; unexpected errors become a generic 500.</summary>
public sealed class AppExceptionHandler(IProblemDetailsService problems, ILogger<AppExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, code, title) = exception switch
        {
            ValidationException v => (StatusCodes.Status400BadRequest, v.Code, "Validation failed"),
            NotFoundException n => (StatusCodes.Status404NotFound, n.Code, "Not found"),
            ConflictException c => (StatusCodes.Status409Conflict, c.Code, "Conflict"),
            UnauthorizedException u => (StatusCodes.Status401Unauthorized, u.Code, "Unauthorized"),
            ForbiddenException f => (StatusCodes.Status403Forbidden, f.Code, "Forbidden"),
            BadHttpRequestException b => (b.StatusCode, "bad_request", "Bad request"),
            _ => (StatusCodes.Status500InternalServerError, "internal_error", "Unexpected error"),
        };

        if (status >= 500) logger.LogError(exception, "Unhandled exception");

        var details = exception is ValidationException ve
            ? new ValidationProblemDetails(ve.Errors)
            : new ProblemDetails();
        details.Status = status;
        details.Title = title;
        details.Detail = status >= 500 ? "An unexpected error occurred. Use the correlation id to report it." : exception.Message;
        details.Extensions["code"] = code;
        details.Extensions["correlationId"] = context.TraceIdentifier;
        details.Extensions["traceId"] = Activity.Current?.TraceId.ToString();

        context.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = details, Exception = exception });
    }
}
