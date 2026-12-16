using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentStateTests
{
    private static Payment NewPayment() => Payment.Create("cust-1", "key-1", 1, 350m, 2.50m);

    [Fact]
    public void New_Payment_Is_Initiated()
    {
        Assert.Equal(PaymentStatus.Initiated, NewPayment().Status);
    }

    [Fact]
    public void Initiated_To_FundsHeld()
    {
        var p = NewPayment();
        p.HoldFunds();
        Assert.Equal(PaymentStatus.FundsHeld, p.Status);
    }

    [Fact]
    public void Happy_Path_Ends_Completed()
    {
        var p = NewPayment();
        p.HoldFunds();
        p.SendToBiller();
        p.Complete();
        Assert.Equal(PaymentStatus.Completed, p.Status);
    }

    [Fact]
    public void Failed_Payment_Can_Be_Refunded()
    {
        var p = NewPayment();
        p.HoldFunds();
        p.SendToBiller();
        p.Fail();
        p.Refund();
        Assert.Equal(PaymentStatus.Refunded, p.Status);
    }

    [Fact]
    public void Unknown_Is_Never_Refunded()
    {
        var p = NewPayment();
        p.HoldFunds();
        p.SendToBiller();
        p.MarkUnknown();
        Assert.Throws<InvalidPaymentTransitionException>(() => p.Refund());
    }

    [Fact]
    public void Cannot_Complete_From_Initiated()
    {
        var p = NewPayment();
        Assert.Throws<InvalidPaymentTransitionException>(() => p.Complete());
    }

    [Fact]
    public void Completed_Is_Final()
    {
        var p = NewPayment();
        p.HoldFunds();
        p.SendToBiller();
        p.Complete();
        Assert.Throws<InvalidPaymentTransitionException>(() => p.Fail());
    }
}