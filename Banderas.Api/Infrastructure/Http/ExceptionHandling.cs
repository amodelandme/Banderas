using Microsoft.AspNetCore.Diagnostics;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The options for <c>UseExceptionHandler</c>, which turns every exception into an RFC 9457 ProblemDetails.
/// The middleware offers the exception to the registered <see cref="IExceptionHandler"/>s in registration
/// order: <see cref="ValidationExceptionHandler"/> and <see cref="BanderasExceptionHandler"/> from
/// <see cref="HttpSetup.AddHttp"/>, then the features' own (Health Analysis's 503). One that no handler
/// takes reaches the fallback here, which logs it and returns a generic 500.
/// </summary>
public static class ExceptionHandling
{
    /// <summary>A new options instance: the options object is mutable, so each host gets its own.</summary>
    public static ExceptionHandlerOptions CreateOptions() =>
        new()
        {
            // Runs only when every IExceptionHandler returned false, so it stays last whatever the features
            // register. An IExceptionHandler registered in AddHttp would run before the features' handlers.
            ExceptionHandler = WriteUnhandledAsync,

            // The handlers and this fallback write their own logs (Health Analysis's 503 warning, the 500
            // error below). Without this, .NET 10 suppresses the middleware's own Error log only for an
            // IExceptionHandler, and a 500 would be logged twice.
            SuppressDiagnosticsCallback = _ => true,
        };

    private static async Task WriteUnhandledAsync(HttpContext context)
    {
        Exception? exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;

        context
            .RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(ExceptionHandling))
            .LogError(
                exception,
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
