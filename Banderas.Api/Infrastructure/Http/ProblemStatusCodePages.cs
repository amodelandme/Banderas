namespace Banderas.Api.Infrastructure.Http;

public static class ProblemStatusCodePages
{
    /// <summary>
    /// Writes a ProblemDetails for an error response that has no body yet, such as routing's 404 for an unknown
    /// path and 405 for a method the route doesn't accept (KI-011). A response that already has a body (every
    /// ProblemDetails the API writes, the 429, the health probes) is left alone. Call it right after
    /// <c>UseExceptionHandler</c>, so it sees every response on the way out.
    /// </summary>
    public static IApplicationBuilder UseProblemStatusCodePages(this IApplicationBuilder app) =>
        app.UseStatusCodePages(context =>
            ProblemResponses.WriteAsync(
                context.HttpContext,
                ProblemResponses.ForFrameworkError(
                    context.HttpContext,
                    context.HttpContext.Response.StatusCode
                )
            )
        );
}
