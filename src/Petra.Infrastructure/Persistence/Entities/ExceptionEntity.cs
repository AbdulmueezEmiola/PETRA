namespace Petra.Infrastructure.Persistence.Entities;

public sealed class ExceptionEntity
{
    public Guid ExceptionId { get; set; }
    public Guid PaymentId { get; set; }
    public string RuleCode { get; set; } = default!;
    public string Severity { get; set; } = default!;
    public string Status { get; set; } = default!;
    public string Message { get; set; } = default!;
    public DateTimeOffset RaisedAt { get; set; }
    public byte[] RowVersion { get; set; } = default!;
}