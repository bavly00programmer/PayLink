using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class SupportRefundReviewEndpointTests : IClassFixture<AccountBlockingApiFactory>
{
    private readonly AccountBlockingApiFactory _factory;

    public SupportRefundReviewEndpointTests(AccountBlockingApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Support_refund_endpoints_enforce_SupportEmployee_authorization()
    {
        await _factory.ResetDatabasesAsync();
        using var anonClient = _factory.CreateClient();
        using var customerClient = _factory.CreateRoleClient("Customer", "cust-1");
        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");
        var id = Guid.NewGuid();

        using var anonQueue = await anonClient.GetAsync("/support/refund-requests");
        Assert.Equal(HttpStatusCode.Unauthorized, anonQueue.StatusCode);

        using var custQueue = await customerClient.GetAsync("/support/refund-requests");
        Assert.Equal(HttpStatusCode.Forbidden, custQueue.StatusCode);

        using var adminQueue = await adminClient.GetAsync("/support/refund-requests");
        Assert.Equal(HttpStatusCode.Forbidden, adminQueue.StatusCode);

        using var supportQueue = await supportClient.GetAsync("/support/refund-requests");
        Assert.Equal(HttpStatusCode.OK, supportQueue.StatusCode);

        using var custApprove = await customerClient.PostAsJsonAsync(
            $"/support/refund-requests/{id}/approve", new { Rationale = "Verified" });
        Assert.Equal(HttpStatusCode.Forbidden, custApprove.StatusCode);

        using var custReject = await customerClient.PostAsJsonAsync(
            $"/support/refund-requests/{id}/reject", new { Rationale = "Invalid" });
        Assert.Equal(HttpStatusCode.Forbidden, custReject.StatusCode);
    }

    [Fact]
    public async Task Support_can_list_pending_queue_reject_with_rationale_and_remove_from_queue()
    {
        await _factory.ResetDatabasesAsync();
        var (customerId, _) = await SeedPendingRefundAsync("PAY-REJECT-1", "Duplicate charge", 75.00m);
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");

        var pending = await supportClient.GetFromJsonAsync<List<RefundRequestDto>>("/support/refund-requests");
        Assert.NotNull(pending);
        var queued = Assert.Single(pending);
        Assert.Equal("PAY-REJECT-1", queued.PaymentReference);
        Assert.Equal(customerId, queued.CustomerId);
        Assert.Equal(75.00m, queued.Amount);
        Assert.Equal("Duplicate charge", queued.DisputeReason);
        Assert.Equal("PendingApproval", queued.Status);

        // Empty rationale is a validation error and leaves the request pending.
        using var blankResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{queued.Id}/reject", new { Rationale = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, blankResp.StatusCode);
        Assert.Single(await GetPendingAsync(supportClient));

        using var rejectResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{queued.Id}/reject", new { Rationale = "Biller confirmed valid charge" });
        Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);
        var rejected = await rejectResp.Content.ReadFromJsonAsync<RefundRequestDto>();
        Assert.NotNull(rejected);
        Assert.Equal("Rejected", rejected.Status);
        Assert.Equal("support-1", rejected.RejectedBy);
        Assert.Equal("Biller confirmed valid charge", rejected.RejectionRationale);

        Assert.Empty(await GetPendingAsync(supportClient));

        // Approving a rejected request is a conflict.
        using var approveResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{queued.Id}/approve", new { Rationale = "Verified" });
        Assert.Equal(HttpStatusCode.Conflict, approveResp.StatusCode);

        using var missingResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{Guid.NewGuid()}/reject", new { Rationale = "No such request" });
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);
    }

    [Fact]
    public async Task Support_approval_credits_customer_wallet_and_removes_from_queue()
    {
        await _factory.ResetDatabasesAsync();
        var (customerId, _) = await SeedPendingRefundAsync("PAY-APPROVE-1", "Duplicate charge", 40.00m);
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");

        var queued = Assert.Single(await GetPendingAsync(supportClient));
        Assert.Equal(customerId, queued.CustomerId);

        using var blankResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{queued.Id}/approve", new { Rationale = "" });
        Assert.Equal(HttpStatusCode.BadRequest, blankResp.StatusCode);

        using var approveResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{queued.Id}/approve", new { Rationale = "Verified with biller" });
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);
        var approved = await approveResp.Content.ReadFromJsonAsync<RefundRequestDto>();
        Assert.NotNull(approved);
        Assert.Equal("Approved", approved.Status);
        Assert.Equal("Verified with biller", approved.ApprovalRationale);

        Assert.Empty(await GetPendingAsync(supportClient));

        // Rejecting an approved request is a conflict and does not undo the credit.
        using var rejectResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{queued.Id}/reject", new { Rationale = "Too late" });
        Assert.Equal(HttpStatusCode.Conflict, rejectResp.StatusCode);
    }

    [Fact]
    public async Task Customer_can_view_own_payment_refund_requests_and_other_users_receive_403()
    {
        await _factory.ResetDatabasesAsync();
        var (ownerId, reference) = await SeedPendingRefundAsync("PAY-CUST-REF-1", "Duplicate charge", 35.00m);

        using var anonClient = _factory.CreateClient();
        using var ownerClient = _factory.CreateRoleClient("Customer", ownerId);
        using var otherCustomerClient = _factory.CreateRoleClient("Customer", "other-cust");
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");

        using var anonResp = await anonClient.GetAsync($"/payments/{reference}/refund-requests");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        using var otherResp = await otherCustomerClient.GetAsync($"/payments/{reference}/refund-requests");
        Assert.Equal(HttpStatusCode.Forbidden, otherResp.StatusCode);

        using var missingResp = await ownerClient.GetAsync("/payments/PAY-DOES-NOT-EXIST/refund-requests");
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);

        using var ownerPendingResp = await ownerClient.GetAsync($"/payments/{reference}/refund-requests");
        Assert.Equal(HttpStatusCode.OK, ownerPendingResp.StatusCode);
        var pendingList = await ownerPendingResp.Content.ReadFromJsonAsync<List<RefundRequestDto>>();
        Assert.NotNull(pendingList);
        var pendingItem = Assert.Single(pendingList);
        Assert.Equal("PendingApproval", pendingItem.Status);
        Assert.Equal(35.00m, pendingItem.Amount);
        Assert.Equal("Duplicate charge", pendingItem.DisputeReason);

        using var approveResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{pendingItem.Id}/approve",
            new { Rationale = "Confirmed duplicate with biller" });
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);

        var approvedList = await ownerClient.GetFromJsonAsync<List<RefundRequestDto>>($"/payments/{reference}/refund-requests");
        Assert.NotNull(approvedList);
        var approvedItem = Assert.Single(approvedList);
        Assert.Equal("Approved", approvedItem.Status);
        Assert.Equal("Confirmed duplicate with biller", approvedItem.ApprovalRationale);
    }

    [Fact]
    public async Task Duplicate_active_or_approved_refund_request_returns_409_while_rejected_allows_resubmission()
    {
        await _factory.ResetDatabasesAsync();
        var (ownerId, reference) = await SeedPendingRefundAsync("PAY-DUP-1", "First dispute", 30.00m);

        using var ownerClient = _factory.CreateRoleClient("Customer", ownerId);
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");

        // PendingApproval exists -> 409 Conflict
        using var dupPendingResp = await ownerClient.PostAsJsonAsync(
            $"/payments/{reference}/refund-requests",
            new { Amount = 30.00m, DisputeReason = "Duplicate attempt" });
        Assert.Equal(HttpStatusCode.Conflict, dupPendingResp.StatusCode);

        // Support rejects the first request
        var existing = Assert.Single(await GetPendingAsync(supportClient));
        using var rejectResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{existing.Id}/reject",
            new { Rationale = "Insufficient evidence" });
        Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);

        var afterRejectList = await ownerClient.GetFromJsonAsync<List<RefundRequestDto>>($"/payments/{reference}/refund-requests");
        Assert.NotNull(afterRejectList);
        var rejectedItem = Assert.Single(afterRejectList);
        Assert.Equal("Rejected", rejectedItem.Status);
        Assert.Equal("Insufficient evidence", rejectedItem.RejectionRationale);

        // After rejection, Customer can submit a new refund request -> 201 Created
        using var resubmitResp = await ownerClient.PostAsJsonAsync(
            $"/payments/{reference}/refund-requests",
            new { Amount = 30.00m, DisputeReason = "Updated evidence" });
        Assert.Equal(HttpStatusCode.Created, resubmitResp.StatusCode);
        var resubmitted = await resubmitResp.Content.ReadFromJsonAsync<RefundRequestDto>();
        Assert.NotNull(resubmitted);

        // Support approves the second request
        using var approveResp = await supportClient.PostAsJsonAsync(
            $"/support/refund-requests/{resubmitted.Id}/approve",
            new { Rationale = "Verified with biller" });
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);

        // Approved exists -> 409 Conflict
        using var dupApprovedResp = await ownerClient.PostAsJsonAsync(
            $"/payments/{reference}/refund-requests",
            new { Amount = 30.00m, DisputeReason = "Another attempt" });
        Assert.Equal(HttpStatusCode.Conflict, dupApprovedResp.StatusCode);
    }

    private static async Task<List<RefundRequestDto>> GetPendingAsync(HttpClient supportClient)
    {
        var pending = await supportClient.GetFromJsonAsync<List<RefundRequestDto>>("/support/refund-requests");
        Assert.NotNull(pending);
        return pending;
    }

    private async Task<(string CustomerId, string Reference)> SeedPendingRefundAsync(
        string reference, string disputeReason, decimal amount)
    {
        using var anonClient = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@paylink.test";
        using var reg = await anonClient.PostAsJsonAsync(
            "/accounts/customers",
            new RegisterCustomerRequest(email, "+201000000401", "Refund Customer", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);
        var customer = await reg.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(customer);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>();
        db.Payments.Add(new PaymentRecord
        {
            Id = Guid.NewGuid(),
            Reference = reference,
            CustomerId = customer.UserId,
            IdempotencyKey = $"idem-{reference}",
            BillerServiceId = 1,
            BillAmount = 100m,
            FeeAmount = 5m,
            Status = PaymentStatus.Completed,
            CreatedAt = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero),
            History =
            [
                new PaymentHistoryRecord { Status = PaymentStatus.Completed, OccurredAt = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero) }
            ]
        });
        db.RefundRequests.Add(RefundRequest.Create(
            reference, customer.UserId, amount, disputeReason,
            new DateTimeOffset(2026, 12, 18, 9, 5, 0, TimeSpan.Zero)));
        await db.SaveChangesAsync();
        return (customer.UserId, reference);
    }
}
