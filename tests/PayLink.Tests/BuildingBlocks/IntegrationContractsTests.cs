using PayLink.BuildingBlocks.Contracts;

namespace PayLink.Tests.BuildingBlocks;

public sealed class IntegrationContractsTests
{
    [Fact]
    public void PaymentCompletedIntegrationEvent_Carries_Expected_Properties()
    {
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var evt = new PaymentCompletedIntegrationEvent(
            PaymentReference: "PAY-123",
            CustomerId: "cust-1",
            BillerServiceId: 42,
            BillAmount: 100m,
            ServiceFee: 2.50m,
            TotalAmount: 102.50m,
            OccurredAt: now);

        Assert.IsAssignableFrom<IIntegrationEvent>(evt);
        Assert.Equal("PAY-123", evt.PaymentReference);
        Assert.Equal("cust-1", evt.CustomerId);
        Assert.Equal(42, evt.BillerServiceId);
        Assert.Equal(100m, evt.BillAmount);
        Assert.Equal(2.50m, evt.ServiceFee);
        Assert.Equal(102.50m, evt.TotalAmount);
        Assert.Equal(now, evt.OccurredAt);
    }

    [Fact]
    public void PaymentFailedIntegrationEvent_Carries_Expected_Properties_And_FailureReason()
    {
        var now = new DateTimeOffset(2026, 12, 17, 12, 5, 0, TimeSpan.Zero);
        var evt = new PaymentFailedIntegrationEvent(
            PaymentReference: "PAY-456",
            CustomerId: "cust-2",
            BillerServiceId: 7,
            BillAmount: 50m,
            ServiceFee: 2.50m,
            TotalAmount: 52.50m,
            FailureReason: "Biller refused transaction",
            OccurredAt: now);

        Assert.IsAssignableFrom<IIntegrationEvent>(evt);
        Assert.Equal("PAY-456", evt.PaymentReference);
        Assert.Equal("cust-2", evt.CustomerId);
        Assert.Equal(7, evt.BillerServiceId);
        Assert.Equal(50m, evt.BillAmount);
        Assert.Equal(2.50m, evt.ServiceFee);
        Assert.Equal(52.50m, evt.TotalAmount);
        Assert.Equal("Biller refused transaction", evt.FailureReason);
        Assert.Equal(now, evt.OccurredAt);
    }

    [Fact]
    public async Task DefaultFeeCalculator_Returns_Default_Fee_Of_2_50()
    {
        IFeeCalculator calculator = new DefaultFeeCalculator();
        var fee = await calculator.CalculateFeeAsync(billerServiceId: 1, billAmount: 100m);
        Assert.Equal(2.50m, fee);
    }
}
