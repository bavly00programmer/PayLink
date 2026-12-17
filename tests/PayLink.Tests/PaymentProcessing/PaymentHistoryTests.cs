using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentHistoryTests
{
    private static Payment NewPayment() => Payment.Create("cust-1", "key-1", 1, 100m, 2.5m);

    [Fact]
    public void New_Payment_Starts_Its_History_With_Initiated()
    {
        var payment = NewPayment();

        var entry = Assert.Single(payment.History);
        Assert.Equal(PaymentStatus.Initiated, entry.Status);
    }

    [Fact]
    public void Each_Transition_Is_Recorded_In_Order()
    {
        var payment = NewPayment();

        payment.HoldFunds();
        payment.SendToBiller();
        payment.Complete();

        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Completed },
            payment.History.Select(h => h.Status).ToArray());
    }

    [Fact]
    public void Invalid_Transition_Is_Not_Recorded()
    {
        var payment = NewPayment();

        Assert.Throws<InvalidPaymentTransitionException>(() => payment.Complete());

        Assert.Single(payment.History);
    }
}
