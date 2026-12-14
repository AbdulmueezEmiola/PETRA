using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using Petra.Infrastructure.Queue;
using Petra.Mcp.Exceptions;
using Petra.Mcp.SemanticMemory;

namespace Petra.Mcp.Tools;

[McpServerToolType]
public static class ExceptionTools
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [McpServerTool, Description("Reads one exception with its payment and ledger entries. Read-only.")]
    public static async Task<string> GetException(
        McpExceptionReader reader,
        [Description("The exception's id")] Guid exceptionId,
        CancellationToken ct)
    {
        var snapshot = await reader.GetAsync(exceptionId, ct);
        return snapshot is null
            ? JsonSerializer.Serialize(new { error = "not_found" }, JsonOptions)
            : JsonSerializer.Serialize(snapshot, JsonOptions);
    }

    [McpServerTool, Description("Lists currently open (unresolved) exceptions, most severe/oldest first. Read-only.")]
    public static async Task<string> ListOpenExceptions(
        IExceptionQueue queue,
        [Description("Max number of exceptions to return")] int take,
        CancellationToken ct)
    {
        var entries = await queue.ListAsync(0, Math.Clamp(take, 1, 100), ct);
        return JsonSerializer.Serialize(entries, JsonOptions);
    }

    [McpServerTool, Description("Finds past resolved exceptions textually similar to the one being triaged, with how each was decided. Read-only semantic memory.")]
    public static async Task<string> GetSimilarResolvedExceptions(
        ResolvedExceptionCorpus corpus,
        [Description("The exception's id being triaged")] Guid exceptionId,
        [Description("Max number of similar cases to return")] int topK,
        CancellationToken ct)
    {
        var similar = await corpus.FindSimilarAsync(exceptionId, Math.Clamp(topK, 1, 20), ct);
        return JsonSerializer.Serialize(similar, JsonOptions);
    }
}
