using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Tests.BillerCatalog;

public sealed class BillerCatalogAdminServiceTests
{
    private sealed class RecordingAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = [];

        public ValueTask LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class InMemoryBillerCatalogRepository : IBillerCatalogRepository
    {
        private readonly List<Biller> _billers = [];
        private int _nextBillerId = 1;
        private int _nextServiceId = 1;

        public Task<Biller?> FindBillerByIdAsync(int billerId, CancellationToken cancellationToken = default)
            => Task.FromResult(_billers.FirstOrDefault(b => b.Id == billerId));

        public Task<Biller?> FindBillerByCodeAsync(string code, CancellationToken cancellationToken = default)
            => Task.FromResult(_billers.FirstOrDefault(b => string.Equals(b.Code, code.Trim(), StringComparison.OrdinalIgnoreCase)));

        public Task<Biller?> FindBillerByServiceIdAsync(int serviceId, CancellationToken cancellationToken = default)
            => Task.FromResult(_billers.FirstOrDefault(b => b.Services.Any(s => s.Id == serviceId)));

        public Task<bool> ServiceCodeExistsAsync(string serviceCode, int? excludeServiceId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(_billers
                .SelectMany(b => b.Services)
                .Any(s => string.Equals(s.Code, serviceCode.Trim(), StringComparison.OrdinalIgnoreCase) && s.Id != excludeServiceId));

        public Task AddBillerAsync(Biller biller, CancellationToken cancellationToken = default)
        {
            typeof(Biller).GetProperty(nameof(Biller.Id))!.SetValue(biller, _nextBillerId++);
            AssignServiceIds(biller);
            _billers.Add(biller);
            return Task.CompletedTask;
        }

        public Task UpdateBillerAsync(Biller biller, CancellationToken cancellationToken = default)
        {
            AssignServiceIds(biller);
            return Task.CompletedTask;
        }

        private void AssignServiceIds(Biller biller)
        {
            foreach (var service in biller.Services.Where(s => s.Id == 0))
            {
                typeof(BillerService).GetProperty(nameof(BillerService.Id))!.SetValue(service, _nextServiceId++);
                typeof(BillerService).GetProperty(nameof(BillerService.BillerId))!.SetValue(service, biller.Id);
            }
        }
    }

    [Fact]
    public async Task CreateBiller_Persists_Biller_And_Records_Audit_Entry()
    {
        var repo = new InMemoryBillerCatalogRepository();
        var audit = new RecordingAuditLogger();
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var service = new BillerCatalogAdminService(repo, audit, new FixedTimeProvider(now));

        var created = await service.CreateBillerAsync(new CreateBillerCommand("electroco", "ElectroCo"), "admin-42");

        Assert.Equal("ELECTROCO", created.Code);
        Assert.Equal("ElectroCo", created.Name);
        Assert.True(created.IsActive);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal("admin-42", entry.ActorId);
        Assert.Equal("BillerCreated", entry.Action);
        Assert.Equal("Biller", entry.EntityType);
        Assert.Equal(created.Id.ToString(), entry.EntityId);
        Assert.Equal(now, entry.OccurredAt);
    }

    [Fact]
    public async Task Duplicate_Biller_Code_Throws_DuplicateCatalogCodeException()
    {
        var repo = new InMemoryBillerCatalogRepository();
        var service = new BillerCatalogAdminService(repo, new NoOpAuditLogger(), TimeProvider.System);

        await service.CreateBillerAsync(new CreateBillerCommand("ELECTROCO", "ElectroCo"), "admin-1");

        await Assert.ThrowsAsync<DuplicateCatalogCodeException>(() =>
            service.CreateBillerAsync(new CreateBillerCommand("electroco", "Duplicate"), "admin-1"));
    }

    [Fact]
    public async Task AddService_And_Disable_Service_Records_Audit_Entries()
    {
        var repo = new InMemoryBillerCatalogRepository();
        var audit = new RecordingAuditLogger();
        var service = new BillerCatalogAdminService(repo, audit, TimeProvider.System);

        var biller = await service.CreateBillerAsync(new CreateBillerCommand("TOPUPNET", "TopUpNet"), "admin-1");
        var added = await service.AddServiceAsync(
            biller.Id,
            new AddBillerServiceCommand(
                "TOPUP_MOBILE",
                "Mobile Top-Up",
                ServiceFeeCategory.MobileTopUp,
                BillerIntegrationMode.LiveAsync,
                5m,
                500m,
                [new RequiredInputFieldDto("MobileNumber", "Mobile Number", "phone", true)]),
            "admin-2");

        var disabled = await service.SetServiceActiveAsync(added.ServiceId, false, "admin-3");

        Assert.False(disabled.IsActive);
        Assert.Equal(3, audit.Entries.Count);
        Assert.Equal("BillerServiceCreated", audit.Entries[1].Action);
        Assert.Equal("BillerServiceDisabled", audit.Entries[2].Action);
        Assert.Equal("admin-3", audit.Entries[2].ActorId);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
