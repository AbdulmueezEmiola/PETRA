using System.Text.Json;

namespace Petra.Operations.Api.Exceptions;

public sealed record TimelineEvent(
    Guid Id,
    string EventType,
    DateTimeOffset OccurredAt,
    JsonElement Data);