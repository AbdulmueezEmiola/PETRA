namespace Petra.Ingestion.Api.Files;

public sealed record FileStatus(
    Guid FileId,
    string ExternalFileId,
    string ClientId,
    DateTimeOffset ReceivedAt,
    int PaymentCount,
    int ClearedCount,
    int ExceptionCount,
    int PendingCount,
    string Status,
    bool OriginalFileArchived);