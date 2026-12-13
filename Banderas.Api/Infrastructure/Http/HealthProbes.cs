using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The two anonymous health probes. They answer with the status only (<c>Healthy</c> or <c>Unhealthy</c>,
/// 200 or 503), never check names, timings or exception text, because anyone can call them. Never rate limited
/// (#127): an orchestrator polling them must not be refused, or a limit would restart a healthy app.
/// </summary>
public static class HealthProbes
{
    /// <summary>The tag a health check carries to count toward <c>/health/ready</c>.</summary>
    public const string ReadyTag = "ready";

    /// <summary>
    /// <c>/health/live</c> runs no check, so it answers while the process can serve requests: an orchestrator
    /// restarts the app on failure, which a database outage must not cause. <c>/health/ready</c> runs the
    /// checks tagged <see cref="ReadyTag"/> (Postgres), so traffic is held back until they pass.
    /// </summary>
    public static IEndpointRouteBuilder MapHealthProbes(this IEndpointRouteBuilder endpoints)
    {
        endpoints
            .MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
            .AllowAnonymous()
            .DisableRateLimiting();
        endpoints
            .MapHealthChecks(
                "/health/ready",
                new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadyTag) }
            )
            .AllowAnonymous()
            .DisableRateLimiting();

        return endpoints;
    }
}
