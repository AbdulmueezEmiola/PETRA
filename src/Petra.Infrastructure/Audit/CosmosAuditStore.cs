using System.Net;
using Microsoft.Azure.Cosmos;

namespace Petra.Infrastructure.Audit;

public sealed class CosmosAuditStore(Container container) : IAuditStore
{
    public async Task UpsertAsync(AuditEventDocument doc, CancellationToken ct)
    {
        await container.UpsertItemAsync(
            doc,
            new PartitionKey(doc.PaymentId.ToString()),
            cancellationToken: ct);
    }

    public async Task<AuditEventDocument?> GetAsync(Guid eventId, Guid paymentId, CancellationToken ct)
    {
        try
        {
            var response = await container.ReadItemAsync<AuditEventDocument>(
                eventId.ToString(),
                new PartitionKey(paymentId.ToString()),
                cancellationToken: ct);
            return response.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }
}