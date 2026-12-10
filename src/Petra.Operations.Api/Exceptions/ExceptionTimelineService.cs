using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Audit;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Operations.Api.Exceptions;

public sealed class ExceptionTimelineService(
    PetraDbContext db,
    Container auditContainer) : IExceptionTimelineService
{
    public async Task<IReadOnlyList<TimelineEvent>?> ListAsync(Guid exceptionId, CancellationToken ct)
    {
        // The Cosmos documents are partitioned by paymentId, so resolve the
        // exception's paymentId first (a SQL point query, indexed on ExceptionId).
        var paymentId = await db.Set<ExceptionEntity>()
            .AsNoTracking()
            .Where(e => e.ExceptionId == exceptionId)
            .Select(e => (Guid?)e.PaymentId)
            .SingleOrDefaultAsync(ct);

        if (paymentId is null)
            return null;

        // The query's property names are the document's JSON keys (the
        // [JsonProperty] values on AuditEventDocument), not the C# property
        // names: "paymentId", not "PaymentId"; "occurredAt", not "OccurredAt".
        var query = new QueryDefinition(
            "SELECT * FROM c WHERE c.paymentId = @paymentId ORDER BY c.occurredAt")
            .WithParameter("@paymentId", paymentId.Value.ToString());

        var iterator = auditContainer.GetItemQueryIterator<AuditEventDocument>(
            query,
            requestOptions: new QueryRequestOptions
            {
                PartitionKey = new PartitionKey(paymentId.Value.ToString()),
            });

        var events = new List<TimelineEvent>();
        while (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            foreach (var doc in page)
            {
                events.Add(new TimelineEvent(
                    doc.Id,
                    doc.EventType,
                    doc.OccurredAt,
                    ParseData(doc.Data)));
            }
        }

        return events;
    }

    private static JsonElement ParseData(string data)
    {
        // The document's Data is a raw JSON string. Parse it and clone the
        // root element so it survives the JsonDocument's disposal (the
        // document is disposed when this method returns).
        using var doc = JsonDocument.Parse(data);
        return doc.RootElement.Clone();
    }
}