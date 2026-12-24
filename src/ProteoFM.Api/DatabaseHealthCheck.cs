using Microsoft.Extensions.Diagnostics.HealthChecks;
using ProteoFM.Modules.Data;

namespace ProteoFM.Api;

/// <summary>Reports whether this process reaches the database. Without it, no request can succeed.</summary>
internal sealed class DatabaseHealthCheck(ProteoDbContext database) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await database.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The database does not answer.");
}
