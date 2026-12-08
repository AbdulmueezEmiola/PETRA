using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Petra.Infrastructure.Queue;

namespace Petra.Processing.Functions;

public sealed class ExceptionQueueStartupRebuild(
    IServiceProvider services,
    ILogger<ExceptionQueueStartupRebuild> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = services.CreateAsyncScope();
            var rebuilder = scope.ServiceProvider.GetRequiredService<ExceptionQueueRebuilder>();
            await rebuilder.RebuildIfEmptyAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Exception queue rebuild failed at startup.");
        }
    }
}