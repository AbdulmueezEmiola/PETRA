using System.Text.Json;
using StackExchange.Redis;

namespace Petra.Infrastructure.Queue;

public sealed class RedisExceptionQueue(IConnectionMultiplexer redis) : IExceptionQueue
{
    // The braces keep both keys in one slot. Azure Managed Redis is clustered and
    // rejects a transaction that spans slots; the local Redis isn't and doesn't.
    public const string OpenKey = "{exceptions}:open";      // sorted set: exceptionId -> score
    public const string DataKey = "{exceptions}:data";      // hash: exceptionId -> JSON
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task EnqueueAsync(OpenExceptionEntry entry, CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var id = entry.ExceptionId.ToString();
        var payload = JsonSerializer.Serialize(entry, Json);
        var score = Score.For(entry);

        var tran = db.CreateTransaction();
        _ = tran.HashSetAsync(DataKey, id, payload);
        _ = tran.SortedSetAddAsync(OpenKey, id, score);

        if (!await tran.ExecuteAsync())
            throw new InvalidOperationException($"Failed to enqueue exception {id}.");
    }

    public async Task RemoveAsync(Guid exceptionId, CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var id = exceptionId.ToString();

        var tran = db.CreateTransaction();
        _ = tran.SortedSetRemoveAsync(OpenKey, id);
        _ = tran.HashDeleteAsync(DataKey, id);

        if (!await tran.ExecuteAsync())
            throw new InvalidOperationException($"Failed to remove exception {id}.");
    }


    public async Task<IReadOnlyList<OpenExceptionEntry>> ListAsync(int skip, int take, CancellationToken ct)
    {
        var db = redis.GetDatabase();

        // 1. Fetch the page of sorted IDs (Network Call #1)
        var ids = await db.SortedSetRangeByRankAsync(OpenKey, skip, skip + take - 1, Order.Descending);
        if (ids.Length == 0)
            return [];

        // 2. Fetch all matching JSON payloads at once (Network Call #2)
        var jsonEntries = await db.HashGetAsync(DataKey, ids);

        var results = new List<OpenExceptionEntry>(jsonEntries.Length);
        foreach (var json in jsonEntries)
        {
            if (json.HasValue)
                results.Add(JsonSerializer.Deserialize<OpenExceptionEntry>((string)json!, Json)!);
        }

        return results;
    }

    public async Task<int> CountAsync(CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var count = await db.SortedSetLengthAsync(OpenKey);
        return (int)count;
    }

}