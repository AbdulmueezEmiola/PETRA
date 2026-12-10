namespace Petra.Contracts.Events;

public sealed record ExceptionRaised(
    Guid ExceptionId,
    string RuleCode,
    string Severity,
    string EndToEndId,
    string CreditorIbanMasked);