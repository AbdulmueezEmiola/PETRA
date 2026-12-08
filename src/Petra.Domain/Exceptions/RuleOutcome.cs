namespace Petra.Domain.Exceptions;

public sealed record RuleOutcome(string RuleCode, Severity Severity, string Message);