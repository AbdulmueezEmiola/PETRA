namespace Petra.Domain.Payments;

public enum PaymentStatus
{
    Received,
    Cleared,
    Exception,
    AwaitingApproval,
    Released,
    Rejected,
}