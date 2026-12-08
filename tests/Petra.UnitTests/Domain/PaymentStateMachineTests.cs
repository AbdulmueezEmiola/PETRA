using Petra.Domain.Payments;
using Xunit;

namespace Petra.UnitTests.Domain;

public sealed class PaymentStateMachineTests
{
    [Theory]
    [InlineData(PaymentStatus.Received, PaymentStatus.Cleared)]
    [InlineData(PaymentStatus.Received, PaymentStatus.Exception)]
    [InlineData(PaymentStatus.Exception, PaymentStatus.AwaitingApproval)]
    [InlineData(PaymentStatus.AwaitingApproval, PaymentStatus.Released)]
    [InlineData(PaymentStatus.AwaitingApproval, PaymentStatus.Rejected)]
    public void CanTransition_allows_valid(PaymentStatus from, PaymentStatus to)
    {
        Assert.True(PaymentStateMachine.CanTransition(from, to));
    }

    [Theory]
    [InlineData(PaymentStatus.Cleared, PaymentStatus.Received)]
    [InlineData(PaymentStatus.Cleared, PaymentStatus.Exception)]
    [InlineData(PaymentStatus.Rejected, PaymentStatus.Released)]
    [InlineData(PaymentStatus.Released, PaymentStatus.AwaitingApproval)]
    [InlineData(PaymentStatus.Exception, PaymentStatus.Cleared)]
    public void CanTransition_rejects_invalid(PaymentStatus from, PaymentStatus to)
    {
        Assert.False(PaymentStateMachine.CanTransition(from, to));
    }

    [Fact]
    public void Transition_throws_on_invalid()
    {
        var payment = NewPayment(PaymentStatus.Cleared);

        var ex = Assert.Throws<InvalidOperationException>(
            () => PaymentStateMachine.Transition(payment, PaymentStatus.Received));

        Assert.Contains("Cleared", ex.Message);
        Assert.Contains("Received", ex.Message);
        Assert.Equal(PaymentStatus.Cleared, payment.Status); // unchanged
    }

    [Fact]
    public void Transition_moves_to_target_on_valid()
    {
        var payment = NewPayment(PaymentStatus.Received);

        PaymentStateMachine.Transition(payment, PaymentStatus.Cleared);

        Assert.Equal(PaymentStatus.Cleared, payment.Status);
    }

    private static Payment NewPayment(PaymentStatus status) => new()
    {
        PaymentId = Guid.NewGuid(),
        EndToEndId = "INV-1",
        DebtorIban = "GB82WEST12345698765432",
        CreditorIban = "DE89370400440532013000",
        Amount = 1m,
        Currency = "EUR",
        ValueDate = new DateOnly(2027, 1, 15),
        Status = status,
    };
}