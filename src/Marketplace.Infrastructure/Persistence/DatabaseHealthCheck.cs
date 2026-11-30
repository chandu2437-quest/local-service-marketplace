using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Marketplace.Infrastructure.Persistence;

internal sealed class DatabaseHealthCheck(MarketplaceDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database is unreachable.");
}
