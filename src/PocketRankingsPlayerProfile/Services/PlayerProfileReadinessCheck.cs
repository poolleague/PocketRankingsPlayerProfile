using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace PocketRankingsPlayerProfile.Services;

// Proves that the expected projection schema remains reachable rather than reporting configuration alone.
public sealed class PlayerProfileReadinessCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = dataSource.CreateCommand("SELECT EXISTS (SELECT 1 FROM profile.schema_migrations WHERE version=4)");
            command.CommandTimeout = 2;
            return await command.ExecuteScalarAsync(cancellationToken) is true
                ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Player Profile schema unavailable.");
        }
        catch (Exception exception) when (exception is NpgsqlException or TimeoutException or OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Player Profile database unavailable.");
        }
    }
}
