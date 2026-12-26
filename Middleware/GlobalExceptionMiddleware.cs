using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Wacloud.Middleware;

public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            var traceId = context.TraceIdentifier;
            _logger.LogError(
                ex,
                "Unhandled exception for {Method} {Path}. TraceId={TraceId}",
                context.Request.Method,
                context.Request.Path,
                traceId);

            if (context.Response.HasStarted)
                throw;

            if (IsApiRequest(context.Request))
            {
                await WriteApiProblemDetailsAsync(context, ex, traceId);
            }
            else
            {
                context.Response.Redirect("/Home/Error");
            }
        }
    }

    private static bool IsApiRequest(HttpRequest request) =>
        request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
        request.Headers.Accept.Any(h =>
            h is not null && h.Contains("application/json", StringComparison.OrdinalIgnoreCase));

    private async Task WriteApiProblemDetailsAsync(
        HttpContext context,
        Exception exception,
        string traceId)
    {
        var (statusCode, title) = exception switch
        {
            DbUpdateConcurrencyException => (HttpStatusCode.Conflict, "Concurrency conflict"),
            ArgumentException or InvalidOperationException => (HttpStatusCode.BadRequest, "Invalid operation"),
            KeyNotFoundException => (HttpStatusCode.NotFound, "Resource not found"),
            UnauthorizedAccessException => (HttpStatusCode.Forbidden, "Forbidden"),
            _ => (HttpStatusCode.InternalServerError, "An unexpected error occurred")
        };

        var problem = new ProblemDetails
        {
            Status = (int)statusCode,
            Title = title,
            Detail = _environment.IsDevelopment()
                ? exception.Message
                : statusCode == HttpStatusCode.InternalServerError
                    ? "An internal server error occurred. Contact support with the traceId."
                    : exception.Message,
            Instance = context.Request.Path
        };
        problem.Extensions["traceId"] = traceId;

        context.Response.StatusCode = (int)statusCode;
        context.Response.ContentType = "application/problem+json";

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
