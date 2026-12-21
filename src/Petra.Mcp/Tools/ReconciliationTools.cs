using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using Petra.Mcp.Reconciliation;

namespace Petra.Mcp.Tools;

[McpServerToolType]
public static class ReconciliationTools
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [McpServerTool, Description("Finds the ExpectedPayments record matching a payment by EndToEndId, or near-match candidates (same client+currency within tolerance, or a similar EndToEndId) when there is no exact match. Read-only. No IBAN comparison - ExpectedPayments has no IBAN field.")]
    public static async Task<string> FindExpectedPaymentMatches(
        McpReconciliationReader reader,
        [Description("The payment's EndToEndId")] string endToEndId,
        [Description("The payment's client id")] string clientId,
        [Description("The payment's currency")] string currency,
        [Description("The payment's amount")] decimal amount,
        CancellationToken ct)
    {
        var result = await reader.FindMatchesAsync(endToEndId, clientId, currency, amount, ct);
        return JsonSerializer.Serialize(result, JsonOptions);
    }
}
