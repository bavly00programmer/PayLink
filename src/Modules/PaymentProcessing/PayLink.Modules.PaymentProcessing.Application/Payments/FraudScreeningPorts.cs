namespace PayLink.Modules.PaymentProcessing.Application.Payments;

/// <summary>Customer facts owned by the Accounts module (Member 2 provides the adapter).</summary>
public sealed record CustomerRiskProfile(bool IsVerified, bool IsBlocked);

public interface ICustomerRiskProfileProvider
{
    Task<CustomerRiskProfile> GetAsync(string customerId, CancellationToken cancellationToken = default);
}

/// <summary>Recent payment activity, computed from this module's own payment history.</summary>
public sealed record PaymentActivity(decimal TodayTotal, int PaymentsInLastMinute);

public interface IPaymentActivityReader
{
    Task<PaymentActivity> GetAsync(string customerId, CancellationToken cancellationToken = default);
}