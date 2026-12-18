using PayLink.Modules.Audit.Application.Auditing;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed record RefundRequestDto(Guid Id, string PaymentReference, string CustomerId, decimal Amount,
    string DisputeReason, string Status, DateTimeOffset RequestedAtUtc, string? ApprovedBy,
    string? ApprovalRationale, DateTimeOffset? ApprovedAtUtc, string? RejectedBy = null,
    string? RejectionRationale = null, DateTimeOffset? RejectedAtUtc = null);

public interface IRefundRequestRepository
{
    Task AddAsync(RefundRequest request, CancellationToken cancellationToken = default);
    Task<RefundRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task UpdateAsync(RefundRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RefundRequest>> GetPendingAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RefundRequest>> GetByPaymentReferenceAsync(string paymentReference, CancellationToken cancellationToken = default);
    Task<bool> HasActiveOrApprovedAsync(string paymentReference, CancellationToken cancellationToken = default);
}

public sealed class RefundService(IPaymentReader payments, IRefundRequestRepository requests,
    IWalletGateway wallet, IAuditLogger audit, TimeProvider clock, IIntegrationEventPublisher? events = null)
{
    public async Task<RefundRequestDto> RequestAsync(string customerId, string paymentReference,
        decimal amount, string reason, CancellationToken cancellationToken = default)
    {
        var payment = await payments.FindByReferenceAsync(paymentReference, cancellationToken);
        if (payment is null || payment.CustomerId != customerId || payment.Status != PaymentStatus.Completed)
            throw new InvalidOperationException("Only the owner of a completed payment can request a refund.");
        if (amount > payment.TotalAmount) throw new ArgumentOutOfRangeException(nameof(amount), "Refund cannot exceed the original payment total.");
        if (await requests.HasActiveOrApprovedAsync(paymentReference, cancellationToken))
            throw new InvalidOperationException("An active or approved refund request already exists for this payment.");
        var request = RefundRequest.Create(paymentReference, customerId, amount, reason, clock.GetUtcNow());
        await requests.AddAsync(request, cancellationToken);
        await audit.LogAsync(new AuditEntry(customerId, "RefundRequested", "RefundRequest", request.Id.ToString(),
            clock.GetUtcNow(), $"PaymentReference={paymentReference};Amount={request.Amount}"), cancellationToken);
        return ToDto(request);
    }

    public async Task<RefundRequestDto?> ApproveAsync(Guid id, string supportEmployeeId, string rationale,
        CancellationToken cancellationToken = default)
    {
        var request = await requests.FindAsync(id, cancellationToken);
        if (request is null) return null;
        if (string.IsNullOrWhiteSpace(rationale)) throw new ArgumentException("Approval rationale is required.", nameof(rationale));
        if (request.Status == RefundRequestStatus.Approved) return ToDto(request);
        request.Approve(supportEmployeeId, rationale, clock.GetUtcNow());
        // The wallet operation is idempotent by refund request ID, so a retry after a process crash cannot double-credit.
        await wallet.CreditRefundAsync(request.CustomerId, request.Id.ToString("N"), request.Amount, cancellationToken);
        await requests.UpdateAsync(request, cancellationToken);
        var payment = await payments.FindByReferenceAsync(request.PaymentReference, cancellationToken);
        if (payment is not null && events is not null)
            await events.PublishAsync(new RefundCreditedIntegrationEvent(request.Id.ToString("N"), request.PaymentReference,
                request.CustomerId, payment.BillerServiceId, request.Amount, clock.GetUtcNow()), cancellationToken);
        await audit.LogAsync(new AuditEntry(supportEmployeeId, "RefundApproved", "RefundRequest", request.Id.ToString(),
            clock.GetUtcNow(), $"PaymentReference={request.PaymentReference};Amount={request.Amount};Rationale={request.ApprovalRationale}"), cancellationToken);
        return ToDto(request);
    }

    public async Task<RefundRequestDto?> RejectAsync(Guid id, string supportEmployeeId, string rationale,
        CancellationToken cancellationToken = default)
    {
        var request = await requests.FindAsync(id, cancellationToken);
        if (request is null) return null;
        if (string.IsNullOrWhiteSpace(rationale)) throw new ArgumentException("Rejection rationale is required.", nameof(rationale));
        if (request.Status == RefundRequestStatus.Rejected) return ToDto(request);
        request.Reject(supportEmployeeId, rationale, clock.GetUtcNow());
        await requests.UpdateAsync(request, cancellationToken);
        await audit.LogAsync(new AuditEntry(supportEmployeeId, "RefundRejected", "RefundRequest", request.Id.ToString(),
            clock.GetUtcNow(), $"PaymentReference={request.PaymentReference};Amount={request.Amount};Rationale={request.RejectionRationale}"), cancellationToken);
        return ToDto(request);
    }

    public async Task<IReadOnlyList<RefundRequestDto>> GetPendingAsync(CancellationToken cancellationToken = default)
    {
        return (await requests.GetPendingAsync(cancellationToken)).Select(ToDto).ToArray();
    }

    public async Task<IReadOnlyList<RefundRequestDto>> GetByPaymentReferenceAsync(
        string paymentReference,
        CancellationToken cancellationToken = default)
    {
        return (await requests.GetByPaymentReferenceAsync(paymentReference, cancellationToken)).Select(ToDto).ToArray();
    }

    private static RefundRequestDto ToDto(RefundRequest request) => new(request.Id, request.PaymentReference,
        request.CustomerId, request.Amount, request.DisputeReason, request.Status.ToString(), request.RequestedAtUtc,
        request.ApprovedBy, request.ApprovalRationale, request.ApprovedAtUtc,
        request.RejectedBy, request.RejectionRationale, request.RejectedAtUtc);
}
