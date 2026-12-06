namespace Petra.Contracts.Events;

public sealed record ExceptionRaised(Guid ExceptionId, string RuleCode);