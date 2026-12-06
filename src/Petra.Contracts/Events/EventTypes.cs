namespace Petra.Contracts.Events;

public static class EventTypes
{
    public const string PaymentReceived = "payment.received";
    public const string PaymentCleared = "payment.cleared";
    public const string ExceptionRaised = "exception.raised";
    public const string ExceptionResolved = "exception.resolved";
    public const string PaymentDlq = "payment.dlq";
}