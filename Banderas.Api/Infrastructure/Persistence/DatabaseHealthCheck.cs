using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>Healthy when Postgres accepts a connection. Backs <c>/health/ready</c>.</summary>
internal sealed class DatabaseHealthCheck(BanderasDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    ) =>
        // CanConnectAsync returns false rather than throwing when the server can't be reached.
        await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The database can't be reached.");
}
