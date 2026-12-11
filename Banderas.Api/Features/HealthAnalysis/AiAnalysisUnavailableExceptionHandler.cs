using Banderas.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Diagnostics;

namespace Banderas.Api.Features.HealthAnalysis;

/// <summary>
/// Answers <see cref="AiAnalysisUnavailableException"/> with a 503 ProblemDetails and logs a warning: the AI
/// being down is expected, not a bug. <c>UseExceptionHandler</c> asks it after the domain handlers that
/// <c>AddHttp()</c> registers.
/// </summary>
internal sealed class AiAnalysisUnavailableExceptionHandler(
    ILogger<AiAnalysisUnavailableExceptionHandler> logger
) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        if (exception is not AiAnalysisUnavailableException unavailable)
        {
            return false;
        }

        logger.LogWarning(
            unavailable,
            "Flag health analysis is currently unavailable. Reason={Reason}",
            unavailable.Message
        );

        await ProblemResponses.WriteAsync(
            httpContext,
            ProblemResponses.Create(
                httpContext,
                StatusCodes.Status503ServiceUnavailable,
                detail: "The flag health analysis service could not be reached. "
                    + "Please try again later.",
                title: "Flag health analysis is currently unavailable.",
                type: "https://tools.ietf.org/html/rfc9110#section-15.6.4"
            )
        );

        return true;
    }
}
