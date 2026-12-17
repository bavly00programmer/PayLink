using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Tests.Notifications;

public sealed class NotificationEventServiceTests
{
    private static readonly DateTimeOffset OccurredAt = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeContactProvider(CustomerContact? contact) : ICustomerContactProvider
    {
        public Task<CustomerContact?> GetContactAsync(string customerId, CancellationToken cancellationToken = default)
            => Task.FromResult(contact);
    }

    private sealed class FakeCatalogReader(string billerName) : IBillerCatalogReader
    {
        public Task<IReadOnlyList<BillerSummary>> GetActiveBillersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BillerSummary>>([]);

        public Task<BillerWithServices?> GetActiveServicesByBillerCodeAsync(string billerCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerWithServices?>(null);

        public Task<BillerServiceDetails?> GetServiceByIdAsync(int serviceId, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(new BillerServiceDetails(
                ServiceId: serviceId,
                BillerId: 1,
                BillerCode: "ELECTROCO",
                BillerName: billerName,
                BillerIsActive: true,
                Code: "ELECTRO_BILL",
                Name: "Electricity Bill",
                FeeCategory: ServiceFeeCategory.Electricity,
                IntegrationMode: BillerIntegrationMode.LiveSync,
                MinAmount: 10m,
                MaxAmount: 10000m,
                IsActive: true,
                RequiredInputFields: []));

        public Task<BillerServiceDetails?> GetServiceByCodeAsync(string serviceCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(null);
    }

    private static async Task<(NotificationsDbContext Db, NotificationEventService Service)> CreateAsync(CustomerContact? contact)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new NotificationsDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var service = new NotificationEventService(
            db,
            new FakeCatalogReader("ElectroCo"),
            new FakeContactProvider(contact));

        return (db, service);
    }

    private static PaymentCompletedIntegrationEvent CompletedEvent(string reference = "PAY-EVT-1") => new(
        reference,
        "customer-1",
        BillerServiceId: 1,
        BillAmount: 350m,
        ServiceFee: 2.50m,
        TotalAmount: 352.50m,
        OccurredAt);

    [Fact]
    public async Task Completed_Event_Creates_Separate_Pending_Row_Per_Available_Channel()
    {
        var (db, service) = await CreateAsync(new CustomerContact("+201000000000", "customer@paylink.local", "device-token-1"));

        var created = await service.HandleCompletedAsync(CompletedEvent());

        Assert.Equal(3, created.Count);
        Assert.All(created, n => Assert.Equal(NotificationStatus.Pending, n.Status));
        Assert.All(created, n => Assert.Equal(0, n.RetryCount));
        Assert.All(created, n => Assert.Equal(OccurredAt, n.CreatedAt));

        Assert.Equal("+201000000000", created.Single(n => n.Channel == NotificationChannel.SMS).Recipient);
        Assert.Equal("customer@paylink.local", created.Single(n => n.Channel == NotificationChannel.Email).Recipient);
        Assert.Equal("device-token-1", created.Single(n => n.Channel == NotificationChannel.Push).Recipient);

        Assert.All(created, n =>
        {
            Assert.Contains("ElectroCo", n.Message);
            Assert.Contains("PAY-EVT-1", n.Message);
            Assert.Contains("352.50", n.Message);
        });

        Assert.Equal(3, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Failed_Event_Creates_Rows_With_Failure_Reason_And_Release_Wording()
    {
        var (db, service) = await CreateAsync(new CustomerContact("+201000000000", null, "device-token-1"));

        var failed = new PaymentFailedIntegrationEvent(
            "PAY-EVT-2",
            "customer-1",
            BillerServiceId: 1,
            BillAmount: 120m,
            ServiceFee: 2.50m,
            TotalAmount: 122.50m,
            FailureReason: "AquaCo refused the payment: amount exceeds bill amount.",
            OccurredAt);

        var created = await service.HandleFailedAsync(failed);

        // Email target is unavailable, so only SMS and Push rows are created.
        Assert.Equal(2, created.Count);
        Assert.DoesNotContain(created, n => n.Channel == NotificationChannel.Email);

        Assert.All(created, n =>
        {
            Assert.Contains("AquaCo refused the payment: amount exceeds bill amount.", n.Message);
            Assert.Contains("released", n.Message, StringComparison.OrdinalIgnoreCase);
        });
        Assert.Equal(2, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Handling_The_Same_Event_Twice_Does_Not_Duplicate_Channel_Rows()
    {
        var (db, service) = await CreateAsync(new CustomerContact("+201000000000", "customer@paylink.local", "device-token-1"));

        await service.HandleCompletedAsync(CompletedEvent());
        var second = await service.HandleCompletedAsync(CompletedEvent());

        Assert.Empty(second);
        Assert.Equal(3, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task Missing_Contact_Creates_No_Rows_And_Does_Not_Throw()
    {
        var (db, service) = await CreateAsync(contact: null);

        var created = await service.HandleCompletedAsync(CompletedEvent());

        Assert.Empty(created);
        Assert.Equal(0, await db.Notifications.CountAsync());
    }
}
