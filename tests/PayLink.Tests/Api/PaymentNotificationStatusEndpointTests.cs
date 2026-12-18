using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Api.Endpoints;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class PaymentNotificationStatusEndpointTests : IClassFixture<NotificationApiFactory>
{
    private readonly NotificationApiFactory _factory;

    public PaymentNotificationStatusEndpointTests(NotificationApiFactory factory)
    {
        _factory = factory;
    }

    private sealed record NotificationStatusDto(
        string Channel,
        string Status,
        DateTimeOffset CreatedAt,
        DateTimeOffset? UpdatedAt,
        DateTimeOffset? SentAt,
        DateTimeOffset? NextRetryAt);

    private async Task<PaymentResponse> PostPaymentAsync(int billerServiceId, decimal amount, string? customerId = null)
    {
        using var client = _factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                customerId ?? Guid.NewGuid().ToString("N"),
                billerServiceId,
                amount))
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var response = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        return body;
    }

    private async Task WaitForNotificationsSettledAsync(string paymentReference)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var rows = await _factory.GetNotificationsAsync(paymentReference);
            if (rows.Count == 3 && rows.All(n => n.Status == NotificationStatus.Sent))
                return;

            await Task.Delay(50);
        }

        Assert.Fail($"Timed out waiting for notifications to settle for {paymentReference}");
    }

    [Fact]
    public async Task GetNotifications_Returns_NotFound_For_Unknown_Payment_Reference()
    {
        await _factory.EnsureSeededAsync();

        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/payments/UNKNOWN-PAY-999/notifications");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetNotifications_Returns_Statuses_And_Timestamps_Across_All_Lifecycle_States()
    {
        var serviceId = await _factory.EnsureSeededAsync();

        var payment1 = await PostPaymentAsync(serviceId, 100m);
        var payment2 = await PostPaymentAsync(serviceId, 100m);

        await WaitForNotificationsSettledAsync(payment1.Reference);
        await WaitForNotificationsSettledAsync(payment2.Reference);

        var baseTime = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();

            var existing = await db.Notifications
                .Where(n => n.PaymentReference == payment1.Reference || n.PaymentReference == payment2.Reference)
                .ToListAsync();
            db.Notifications.RemoveRange(existing);
            await db.SaveChangesAsync();

            var pending = Notification.CreatePending(
                payment1.Reference, payment1.CustomerId, serviceId,
                NotificationChannel.SMS, "+201000000001", "Subject", "Body", baseTime);

            var pendingRetry = Notification.CreatePending(
                payment1.Reference, payment1.CustomerId, serviceId,
                NotificationChannel.Email, "cust@paylink.test", "Subject", "Body", baseTime);
            pendingRetry.MarkPendingRetry(baseTime.AddSeconds(5), baseTime.AddMinutes(1), "Gateway 503");

            var sent = Notification.CreatePending(
                payment1.Reference, payment1.CustomerId, serviceId,
                NotificationChannel.Push, "device-1", "Subject", "Body", baseTime);
            sent.MarkSent(baseTime.AddSeconds(2));

            var undelivered = Notification.CreatePending(
                payment2.Reference, payment2.CustomerId, serviceId,
                NotificationChannel.SMS, "+201000000002", "Subject", "Body", baseTime);
            undelivered.MarkPendingRetry(baseTime.AddSeconds(5), baseTime.AddSeconds(30), "Timeout");
            undelivered.RecordRetryFailure(baseTime.AddSeconds(35), [TimeSpan.FromSeconds(10)], "Timeout", maxRetries: 1);

            db.Notifications.AddRange(pending, pendingRetry, sent, undelivered);
            await db.SaveChangesAsync();
        }

        using var client = _factory.CreateClient();

        using var resp1 = await client.GetAsync($"/payments/{payment1.Reference}/notifications");
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        var items1 = await resp1.Content.ReadFromJsonAsync<List<NotificationStatusDto>>();
        Assert.NotNull(items1);
        Assert.Equal(3, items1.Count);

        var smsItem = Assert.Single(items1, i => i.Channel == "SMS");
        Assert.Equal("Pending", smsItem.Status);
        Assert.Equal(baseTime, smsItem.CreatedAt);
        Assert.Null(smsItem.UpdatedAt);
        Assert.Null(smsItem.SentAt);
        Assert.Null(smsItem.NextRetryAt);

        var emailItem = Assert.Single(items1, i => i.Channel == "Email");
        Assert.Equal("PendingRetry", emailItem.Status);
        Assert.Equal(baseTime, emailItem.CreatedAt);
        Assert.Equal(baseTime.AddSeconds(5), emailItem.UpdatedAt);
        Assert.Null(emailItem.SentAt);
        Assert.Equal(baseTime.AddMinutes(1), emailItem.NextRetryAt);

        var pushItem = Assert.Single(items1, i => i.Channel == "Push");
        Assert.Equal("Sent", pushItem.Status);
        Assert.Equal(baseTime, pushItem.CreatedAt);
        Assert.Equal(baseTime.AddSeconds(2), pushItem.UpdatedAt);
        Assert.Equal(baseTime.AddSeconds(2), pushItem.SentAt);
        Assert.Null(pushItem.NextRetryAt);

        using var resp2 = await client.GetAsync($"/payments/{payment2.Reference}/notifications");
        Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
        var items2 = await resp2.Content.ReadFromJsonAsync<List<NotificationStatusDto>>();
        Assert.NotNull(items2);
        var undeliveredItem = Assert.Single(items2);
        Assert.Equal("SMS", undeliveredItem.Channel);
        Assert.Equal("Undelivered", undeliveredItem.Status);
        Assert.Equal(baseTime, undeliveredItem.CreatedAt);
        Assert.Equal(baseTime.AddSeconds(35), undeliveredItem.UpdatedAt);
        Assert.Null(undeliveredItem.SentAt);
        Assert.Null(undeliveredItem.NextRetryAt);
    }

    [Fact]
    public async Task GetNotifications_Forbids_Other_Customer_From_Reading_Payment_Notifications()
    {
        var serviceId = await _factory.EnsureSeededAsync();
        var payment = await PostPaymentAsync(serviceId, 100m, customerId: "cust-owner");

        using var otherCustomerClient = _factory.CreateClient();
        otherCustomerClient.DefaultRequestHeaders.Remove("X-Test-Role");
        otherCustomerClient.DefaultRequestHeaders.Remove("X-Test-UserId");
        otherCustomerClient.DefaultRequestHeaders.Add("X-Test-Role", "Customer");
        otherCustomerClient.DefaultRequestHeaders.Add("X-Test-UserId", "cust-other");

        using var response = await otherCustomerClient.GetAsync($"/payments/{payment.Reference}/notifications");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
