namespace PayLink.BuildingBlocks.Contracts;

public interface IIntegrationEvent { DateTimeOffset OccurredAt { get; } }
public interface IIntegrationEventPublisher { ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : IIntegrationEvent; }
public interface IIntegrationEventHandler<in T> where T : IIntegrationEvent { ValueTask HandleAsync(T message, CancellationToken cancellationToken = default); }

public sealed record SettlementFileSubmittedIntegrationEvent(Guid JobId, DateTimeOffset OccurredAt) : IIntegrationEvent;

public sealed record PaymentCompletedIntegrationEvent(
    string PaymentReference,
    string CustomerId,
    int BillerServiceId,
    decimal BillAmount,
    decimal ServiceFee,
    decimal TotalAmount,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

public sealed record PaymentFailedIntegrationEvent(
    string PaymentReference,
    string CustomerId,
    int BillerServiceId,
    decimal BillAmount,
    decimal ServiceFee,
    decimal TotalAmount,
    string FailureReason,
    DateTimeOffset OccurredAt) : IIntegrationEvent;

public sealed record RefundCreditedIntegrationEvent(
    string RefundRequestId, string PaymentReference, string CustomerId, int BillerServiceId,
    decimal Amount, DateTimeOffset OccurredAt) : IIntegrationEvent;

public interface IFeeCalculator
{
    ValueTask<decimal> CalculateFeeAsync(int billerServiceId, decimal billAmount, CancellationToken cancellationToken = default);
}

public sealed class DefaultFeeCalculator : IFeeCalculator
{
    public const decimal DefaultServiceFee = 2.50m;

    public ValueTask<decimal> CalculateFeeAsync(int billerServiceId, decimal billAmount, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(DefaultServiceFee);
}
