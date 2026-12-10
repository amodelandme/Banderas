using Banderas.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// Catches all unhandled exceptions in the pipeline and returns a
/// consistent ProblemDetails response. Domain exceptions are mapped
/// to their declared HTTP status codes. Any other exception goes to the
/// <see cref="IExceptionHandler"/>s the features register, in registration
/// order, so a feature owns the response to its own exceptions. One no handler
/// takes is logged and returned as a generic 500.
/// </summary>
public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger
    )
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (BanderasValidationException ex) when (ex.Errors.Count > 0)
        {
            // Field errors found after loading stored data take the validators' 400 shape.
            await ProblemResponses.WriteAsync(
                context,
                new ValidationProblemDetails(ex.Errors.ToDictionary(e => e.Key, e => e.Value))
                {
                    Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                    Status = ex.StatusCode,
                    Detail = ex.Message,
                    Instance = context.Request.Path,
                }
            );
        }
        catch (BanderasException ex)
        {
            ProblemDetails problem = ProblemResponses.Create(context, ex.StatusCode, ex.Message);
            foreach ((string name, object? value) in ex.ProblemExtensions)
            {
                problem.Extensions[name] = value;
            }

            await ProblemResponses.WriteAsync(context, problem);
        }
        catch (Exception ex)
        {
            foreach (
                IExceptionHandler handler in context.RequestServices.GetServices<IExceptionHandler>()
            )
            {
                if (await handler.TryHandleAsync(context, ex, context.RequestAborted))
                {
                    return;
                }
            }

            _logger.LogError(
                ex,
                "Unhandled exception on {Method} {Path}",
                context.Request.Method,
                context.Request.Path
            );

            await ProblemResponses.WriteAsync(
                context,
                ProblemResponses.Create(
                    context,
                    StatusCodes.Status500InternalServerError,
                    detail: "An internal error occurred. Please try again later.",
                    title: "An unexpected error occurred."
                )
            );
        }
    }
}
