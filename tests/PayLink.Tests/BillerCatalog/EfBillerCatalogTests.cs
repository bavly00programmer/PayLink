using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

namespace PayLink.Tests.BillerCatalog;

public sealed class EfBillerCatalogTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public EfBillerCatalogTests()
    {
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private BillerCatalogDbContext NewContext()
        => new(new DbContextOptionsBuilder<BillerCatalogDbContext>().UseSqlite(_connection).Options);

    [Fact]
    public async Task Seeder_Seeds_Four_Core_Billers_And_Is_Idempotent()
    {
        await using (var db = NewContext())
        {
            await BillerCatalogSeeder.SeedAsync(db);
            await BillerCatalogSeeder.SeedAsync(db);
        }

        await using var readDb = NewContext();
        var reader = new EfBillerCatalogReader(readDb);
        var billers = await reader.GetActiveBillersAsync();

        Assert.Equal(4, billers.Count);
        Assert.Contains(billers, b => b.Code == "ELECTROCO" && b.Services.Any(s => s.IntegrationMode == BillerIntegrationMode.LiveSync && s.RequiredInputFields.Any(f => f.FieldName == "MeterNumber")));
        Assert.Contains(billers, b => b.Code == "AQUACO" && b.Services.Any(s => s.IntegrationMode == BillerIntegrationMode.LiveSync && s.RequiredInputFields.Any(f => f.FieldName == "AccountNumber")));
        Assert.Contains(billers, b => b.Code == "TOPUPNET" && b.Services.Any(s => s.IntegrationMode == BillerIntegrationMode.LiveAsync && s.RequiredInputFields.Any(f => f.FieldName == "MobileNumber")));
        Assert.Contains(billers, b => b.Code == "NETCO" && b.Services.Any(s => s.IntegrationMode == BillerIntegrationMode.Batch && s.RequiredInputFields.Any(f => f.FieldName == "AccountNumber")));
    }

    [Fact]
    public async Task Customer_Reader_Filters_Out_Inactive_Billers_And_Services_While_Internal_Lookup_Finds_Them()
    {
        int disabledServiceId;
        int inactiveBillerServiceId;

        await using (var db = NewContext())
        {
            var repo = new EfBillerCatalogRepository(db);

            var activeBiller = Biller.Create("TESTCO", "TestCo");
            var activeService = activeBiller.AddService("TEST_ACTIVE", "Active Svc", ServiceFeeCategory.Electricity, BillerIntegrationMode.LiveSync, 10m, 1000m, []);
            var disabledService = activeBiller.AddService("TEST_DISABLED", "Disabled Svc", ServiceFeeCategory.Electricity, BillerIntegrationMode.LiveSync, 10m, 1000m, [], isActive: false);
            await repo.AddBillerAsync(activeBiller);

            var inactiveBiller = Biller.Create("OLDCO", "OldCo", isActive: false);
            var oldService = inactiveBiller.AddService("OLD_SVC", "Old Svc", ServiceFeeCategory.Water, BillerIntegrationMode.LiveSync, 10m, 1000m, []);
            await repo.AddBillerAsync(inactiveBiller);

            disabledServiceId = disabledService.Id;
            inactiveBillerServiceId = oldService.Id;
            Assert.True(activeService.Id > 0);
        }

        await using var readDb = NewContext();
        var reader = new EfBillerCatalogReader(readDb);

        var activeBillers = await reader.GetActiveBillersAsync();
        Assert.DoesNotContain(activeBillers, b => b.Code == "OLDCO");

        var testCo = await reader.GetActiveServicesByBillerCodeAsync("testco");
        Assert.NotNull(testCo);
        Assert.Single(testCo.Services);
        Assert.Equal("TEST_ACTIVE", testCo.Services[0].Code);

        Assert.Null(await reader.GetActiveServicesByBillerCodeAsync("OLDCO"));

        var internalDisabled = await reader.GetServiceByIdAsync(disabledServiceId);
        Assert.NotNull(internalDisabled);
        Assert.False(internalDisabled.IsActive);

        var internalByCode = await reader.GetServiceByCodeAsync("OLD_SVC");
        Assert.NotNull(internalByCode);
        Assert.Equal(inactiveBillerServiceId, internalByCode.ServiceId);
        Assert.False(internalByCode.BillerIsActive);
    }

    [Fact]
    public async Task Repository_Persists_Service_Updates_And_Replaced_Required_Input_Fields()
    {
        int billerId;
        int serviceId;

        await using (var db = NewContext())
        {
            var repo = new EfBillerCatalogRepository(db);
            var biller = Biller.Create("CUSTOMCO", "CustomCo");
            var svc = biller.AddService(
                "CUSTOM_SVC",
                "Initial Name",
                ServiceFeeCategory.Internet,
                BillerIntegrationMode.Batch,
                10m,
                500m,
                [RequiredInputField.Create("OldField", "Old Field", "string", true)]);
            await repo.AddBillerAsync(biller);
            billerId = biller.Id;
            serviceId = svc.Id;
        }

        await using (var db = NewContext())
        {
            var repo = new EfBillerCatalogRepository(db);
            var loaded = await repo.FindBillerByIdAsync(billerId);
            Assert.NotNull(loaded);
            var svc = loaded.Services.Single(s => s.Id == serviceId);
            svc.Update(
                "Updated Name",
                ServiceFeeCategory.Electricity,
                BillerIntegrationMode.LiveSync,
                25m,
                2500m,
                [RequiredInputField.Create("MeterNumber", "Meter Number", "string", true)]);
            await repo.UpdateBillerAsync(loaded);
        }

        await using var readDb = NewContext();
        var reloaded = await new EfBillerCatalogReader(readDb).GetServiceByIdAsync(serviceId);
        Assert.NotNull(reloaded);
        Assert.Equal("Updated Name", reloaded.Name);
        Assert.Equal(ServiceFeeCategory.Electricity, reloaded.FeeCategory);
        Assert.Equal(BillerIntegrationMode.LiveSync, reloaded.IntegrationMode);
        Assert.Equal(25m, reloaded.MinAmount);
        Assert.Equal(2500m, reloaded.MaxAmount);
        var field = Assert.Single(reloaded.RequiredInputFields);
        Assert.Equal("MeterNumber", field.FieldName);
    }
}
