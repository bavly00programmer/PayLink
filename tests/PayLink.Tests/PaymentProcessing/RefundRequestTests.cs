using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.PaymentProcessing;

public sealed class RefundRequestTests
{
    [Fact]
    public async Task Customer_can_request_refund_and_support_approval_credits_wallet_without_mutating_completed_payment()
    {
        await using var fixture = await RefundFixture.CreateAsync();
        var completed = await fixture.SeedCompletedPaymentAsync("cust-1", 1, 100.00m, 2.50m);

        var requested = await fixture.Service.RequestAsync("cust-1", completed.Reference, 102.50m, "Duplicate charge");

        Assert.Equal("PendingApproval", requested.Status);
        Assert.Equal(102.50m, requested.Amount);
        Assert.Single(await fixture.Service.GetPendingAsync());

        var approved = await fixture.Service.ApproveAsync(requested.Id, "support-7", "Verified with biller");

        Assert.NotNull(approved);
        Assert.Equal("Approved", approved.Status);
        Assert.Equal("support-7", approved.ApprovedBy);
        Assert.Equal("Verified with biller", approved.ApprovalRationale);
        Assert.NotNull(approved.ApprovedAtUtc);
        Assert.Empty(await fixture.Service.GetPendingAsync());

        // FR-27: Original payment must remain Completed.
        var reloadedPayment = await fixture.Payments.FindByReferenceAsync(completed.Reference);
        Assert.NotNull(reloadedPayment);
        Assert.Equal(PaymentStatus.Completed, reloadedPayment.Status);

        // Wallet credited once and integration event published.
        var credit = Assert.Single(fixture.Wallet.RefundCredits);
        Assert.Equal(("cust-1", requested.Id.ToString("N"), 102.50m), credit);
        var evt = Assert.Single(fixture.Events.Published.OfType<RefundCreditedIntegrationEvent>());
        Assert.Equal(completed.Reference, evt.PaymentReference);
        Assert.Equal(102.50m, evt.Amount);

        // Audit entries emitted for both request and approval.
        Assert.Contains(fixture.Audit.Entries, e => e.Action == "RefundRequested" && e.ActorId == "cust-1");
        Assert.Contains(fixture.Audit.Entries, e => e.Action == "RefundApproved" && e.ActorId == "support-7");

        // Idempotent re-approval does not double-credit.
        var reapproved = await fixture.Service.ApproveAsync(requested.Id, "support-7", "Retry");
        Assert.NotNull(reapproved);
        Assert.Single(fixture.Wallet.RefundCredits);
    }

    [Fact]
    public async Task Support_rejection_with_rationale_removes_request_from_pending_without_crediting_wallet()
    {
        await using var fixture = await RefundFixture.CreateAsync();
        var completed = await fixture.SeedCompletedPaymentAsync("cust-1", 1, 100.00m, 2.50m);
        var requested = await fixture.Service.RequestAsync("cust-1", completed.Reference, 50.00m, "Duplicate charge");

        var rejected = await fixture.Service.RejectAsync(requested.Id, "support-7", "Biller confirmed the charge was valid");

        Assert.NotNull(rejected);
        Assert.Equal("Rejected", rejected.Status);
        Assert.Equal("support-7", rejected.RejectedBy);
        Assert.Equal("Biller confirmed the charge was valid", rejected.RejectionRationale);
        Assert.NotNull(rejected.RejectedAtUtc);
        Assert.Empty(await fixture.Service.GetPendingAsync());
        Assert.Empty(fixture.Wallet.RefundCredits);
        Assert.Contains(fixture.Audit.Entries, e => e.Action == "RefundRejected" && e.ActorId == "support-7");

        // Idempotent re-rejection still requires a rationale.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Service.RejectAsync(requested.Id, "support-7", "  "));

        // Idempotent re-rejection does not change the recorded rationale.
        var rerejected = await fixture.Service.RejectAsync(requested.Id, "support-7", "Retry");
        Assert.NotNull(rerejected);
        Assert.Equal("Rejected", rerejected.Status);
        Assert.Equal("Biller confirmed the charge was valid", rerejected.RejectionRationale);

        // A rejected request can no longer be approved.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.ApproveAsync(requested.Id, "support-7", "Verified with biller"));
        Assert.Empty(fixture.Wallet.RefundCredits);
    }

    [Fact]
    public async Task Reject_and_approve_require_a_rationale()
    {
        await using var fixture = await RefundFixture.CreateAsync();
        var completed = await fixture.SeedCompletedPaymentAsync("cust-1", 1, 100.00m, 2.50m);
        var requested = await fixture.Service.RequestAsync("cust-1", completed.Reference, 10.00m, "Wrong bill");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Service.RejectAsync(requested.Id, "support-7", "  "));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Service.ApproveAsync(requested.Id, "support-7", ""));
        Assert.Single(await fixture.Service.GetPendingAsync());
        Assert.Null(await fixture.Service.RejectAsync(Guid.NewGuid(), "support-7", "No such request"));
    }

    [Fact]
    public async Task RequestAsync_rejects_non_completed_payment_wrong_owner_or_excess_amount()
    {
        await using var fixture = await RefundFixture.CreateAsync();
        var completed = await fixture.SeedCompletedPaymentAsync("cust-1", 1, 50.00m, 2.50m);
        var failed = await fixture.SeedFailedPaymentAsync("cust-1", 1, 50.00m, 2.50m);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.RequestAsync("cust-2", completed.Reference, 10m, "Not mine"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.RequestAsync("cust-1", failed.Reference, 10m, "Failed payment"));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            fixture.Service.RequestAsync("cust-1", completed.Reference, 52.51m, "Too much"));
    }

    [Fact]
    public async Task RequestAsync_rejects_duplicate_pending_or_approved_request_but_allows_resubmission_after_rejection()
    {
        await using var fixture = await RefundFixture.CreateAsync();
        var completed = await fixture.SeedCompletedPaymentAsync("cust-1", 1, 50.00m, 2.50m);

        var first = await fixture.Service.RequestAsync("cust-1", completed.Reference, 20.00m, "First dispute");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.RequestAsync("cust-1", completed.Reference, 20.00m, "Duplicate pending"));

        await fixture.Service.RejectAsync(first.Id, "support-1", "Need more details");

        var second = await fixture.Service.RequestAsync("cust-1", completed.Reference, 20.00m, "Resubmitted dispute");
        Assert.Equal("PendingApproval", second.Status);

        var allForPayment = await fixture.Service.GetByPaymentReferenceAsync(completed.Reference);
        Assert.Equal(2, allForPayment.Count);

        await fixture.Service.ApproveAsync(second.Id, "support-1", "Verified");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.RequestAsync("cust-1", completed.Reference, 10.00m, "Duplicate approved"));
    }

    private sealed class RecordingAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = [];

        public ValueTask LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingEventPublisher : IIntegrationEventPublisher
    {
        public List<object> Published { get; } = [];

        public ValueTask PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent
        {
            Published.Add(integrationEvent);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RefundWalletGateway : IWalletGateway
    {
        public List<(string CustomerId, string RefundRequestId, decimal Amount)> RefundCredits { get; } = [];

        public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task CreditAgentCommissionAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task CreditRefundAsync(string customerId, string refundRequestId, decimal amount, CancellationToken cancellationToken = default)
        {
            RefundCredits.Add((customerId, refundRequestId, amount));
            return Task.CompletedTask;
        }
    }

    private sealed class RefundFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly PaymentProcessingDbContext _db;

        public IPaymentReader Payments { get; }
        public RefundWalletGateway Wallet { get; } = new();
        public RecordingAuditLogger Audit { get; } = new();
        public RecordingEventPublisher Events { get; } = new();
        public RefundService Service { get; }

        private RefundFixture(SqliteConnection connection, PaymentProcessingDbContext db)
        {
            _connection = connection;
            _db = db;
            var repo = new EfPaymentRepository(db);
            Payments = repo;
            Service = new RefundService(repo, new EfRefundRequestRepository(db), Wallet, Audit, TimeProvider.System, Events);
        }

        public static async Task<RefundFixture> CreateAsync()
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<PaymentProcessingDbContext>().UseSqlite(connection).Options;
            var db = new PaymentProcessingDbContext(options);
            await db.Database.EnsureCreatedAsync();
            return new RefundFixture(connection, db);
        }

        public async Task<Payment> SeedCompletedPaymentAsync(string customerId, int billerServiceId, decimal bill, decimal fee)
        {
            var payment = Payment.Create(customerId, Guid.NewGuid().ToString("N"), billerServiceId, bill, fee);
            payment.HoldFunds();
            payment.SendToBiller();
            payment.Complete();
            await new EfPaymentRepository(_db).AddAsync(payment);
            return payment;
        }

        public async Task<Payment> SeedFailedPaymentAsync(string customerId, int billerServiceId, decimal bill, decimal fee)
        {
            var payment = Payment.Create(customerId, Guid.NewGuid().ToString("N"), billerServiceId, bill, fee);
            payment.HoldFunds();
            payment.SendToBiller();
            payment.Fail();
            await new EfPaymentRepository(_db).AddAsync(payment);
            return payment;
        }

        public async ValueTask DisposeAsync()
        {
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
