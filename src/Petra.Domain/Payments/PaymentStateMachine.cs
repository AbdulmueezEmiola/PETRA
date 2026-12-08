namespace Petra.Domain.Payments;

public static class PaymentStateMachine
{
    private static readonly Dictionary<PaymentStatus, PaymentStatus[]> Allowed = new()
    {
        [PaymentStatus.Received] = new[] { PaymentStatus.Cleared, PaymentStatus.Exception },
        [PaymentStatus.Exception] = new[] { PaymentStatus.AwaitingApproval },
        [PaymentStatus.AwaitingApproval] = new[] { PaymentStatus.Released, PaymentStatus.Rejected },
        [PaymentStatus.Released] = Array.Empty<PaymentStatus>(),
        [PaymentStatus.Rejected] = Array.Empty<PaymentStatus>(),
        [PaymentStatus.Cleared] = Array.Empty<PaymentStatus>(),
    };

    public static bool CanTransition(PaymentStatus from, PaymentStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static void Transition(Payment payment, PaymentStatus to)
    {
        if (!CanTransition(payment.Status, to))
        {
            throw new InvalidOperationException(
                $"Invalid payment status transition: {payment.Status} -> {to}.");
        }
        payment.Status = to;
    }
}