using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Petra.Infrastructure.Persistence;

public static class PetraDbContextSetup
{
    /// <summary>
    /// Registers <see cref="PetraDbContext"/> with transient SQL failures retried.
    /// Code that opens its own transaction must run it inside
    /// <c>db.Database.CreateExecutionStrategy()</c>: EF Core throws
    /// <see cref="InvalidOperationException"/> otherwise, because it can only
    /// safely retry a whole transaction, not one statement within it.
    /// </summary>
    public static IServiceCollection AddPetraDbContext(
        this IServiceCollection services, IConfiguration config)
    {
        // EF accepts a missing connection string until the first query, by which
        // point the rules consumer would be dead-lettering valid payments.
        var connectionString = config.GetConnectionString("Petra");
        if (string.IsNullOrEmpty(connectionString))
            throw new InvalidOperationException("ConnectionStrings:Petra is not configured.");

        // EF's defaults (6 retries, 30s max delay) add up to roughly a minute of
        // waiting, which leaves time for a paused serverless database to resume.
        return services.AddDbContext<PetraDbContext>(o => o.UseSqlServer(
            connectionString,
            sql => sql.EnableRetryOnFailure()));
    }
}
