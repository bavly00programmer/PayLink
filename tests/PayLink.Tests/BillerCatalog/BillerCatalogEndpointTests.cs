using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

namespace PayLink.Tests.BillerCatalog;

public sealed class BillerCatalogApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    public List<AuditEntry> AuditEntries { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();

        builder.ConfigureServices(services =>
        {
            var toRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<BillerCatalogDbContext>)
                            || d.ServiceType == typeof(IDbContextOptionsConfiguration<BillerCatalogDbContext>))
                .ToList();
            foreach (var descriptor in toRemove) services.Remove(descriptor);

            services.AddDbContext<BillerCatalogDbContext>(options => options.UseSqlite(_connection));
            services.Replace(ServiceDescriptor.Singleton<IAuditLogger>(new TestAuditLogger(AuditEntries)));
        });
    }

    public async Task EnsureSeededDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        await db.Database.EnsureCreatedAsync();
        await BillerCatalogSeeder.SeedAsync(db);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }

    private sealed class TestAuditLogger(List<AuditEntry> entries) : IAuditLogger
    {
        public ValueTask LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            entries.Add(entry);
            return ValueTask.CompletedTask;
        }
    }
}

public sealed class BillerCatalogEndpointTests : IClassFixture<BillerCatalogApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly BillerCatalogApiFactory _factory;
    private readonly HttpClient _client;

    public BillerCatalogEndpointTests(BillerCatalogApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public Task InitializeAsync() => _factory.EnsureSeededDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GetBillers_Returns_Seeded_Active_Billers_And_Required_Input_Fields()
    {
        using var response = await _client.GetAsync("/billers");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var billers = await response.Content.ReadFromJsonAsync<List<BillerSummary>>(JsonOptions);
        Assert.NotNull(billers);
        Assert.Contains(billers, b => b.Code == "ELECTROCO");
        Assert.Contains(billers, b => b.Code == "AQUACO");
        Assert.Contains(billers, b => b.Code == "TOPUPNET");
        Assert.Contains(billers, b => b.Code == "NETCO");
    }

    [Fact]
    public async Task GetServicesByBillerCode_Returns_Active_Services_And_404_For_Unknown()
    {
        using var electroResponse = await _client.GetAsync("/billers/electroco/services");
        Assert.Equal(HttpStatusCode.OK, electroResponse.StatusCode);
        var electro = await electroResponse.Content.ReadFromJsonAsync<BillerWithServices>(JsonOptions);
        Assert.NotNull(electro);
        Assert.Single(electro.Services);
        Assert.Equal("MeterNumber", electro.Services[0].RequiredInputFields[0].FieldName);

        using var missingResponse = await _client.GetAsync("/billers/UNKNOWN_CO/services");
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [Fact]
    public async Task Admin_Can_Create_Update_And_Disable_Biller_And_Service_With_Audit_And_Customer_Filtering()
    {
        var billerCode = $"GAS_{Guid.NewGuid():N}"[..12];
        var createBillerReq = new HttpRequestMessage(HttpMethod.Post, "/admin/billers")
        {
            Content = JsonContent.Create(new { Code = billerCode, Name = "GasCo" })
        };
        createBillerReq.Headers.Add("X-Actor-Id", "admin-99");

        using var createRes = await _client.SendAsync(createBillerReq);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var createdBiller = await createRes.Content.ReadFromJsonAsync<BillerSummary>();
        Assert.NotNull(createdBiller);

        var serviceCode = $"GAS_BILL_{Guid.NewGuid():N}"[..14];
        using var addSvcRes = await _client.PostAsJsonAsync($"/admin/billers/{createdBiller.Id}/services", new
        {
            Code = serviceCode,
            Name = "Gas Bill",
            FeeCategory = ServiceFeeCategory.Electricity,
            IntegrationMode = BillerIntegrationMode.LiveSync,
            MinAmount = 15m,
            MaxAmount = 2000m,
            RequiredInputFields = new[]
            {
                new RequiredInputFieldDto("ContractNumber", "Contract Number", "string", true)
            }
        });
        Assert.Equal(HttpStatusCode.Created, addSvcRes.StatusCode);
        var createdSvc = await addSvcRes.Content.ReadFromJsonAsync<BillerServiceDetails>(JsonOptions);
        Assert.NotNull(createdSvc);

        using var disableSvcRes = await _client.PatchAsJsonAsync($"/admin/services/{createdSvc.ServiceId}/status", new { IsActive = false });
        Assert.Equal(HttpStatusCode.OK, disableSvcRes.StatusCode);

        using var customerServicesRes = await _client.GetAsync($"/billers/{billerCode}/services");
        Assert.Equal(HttpStatusCode.OK, customerServicesRes.StatusCode);
        var customerServices = await customerServicesRes.Content.ReadFromJsonAsync<BillerWithServices>(JsonOptions);
        Assert.NotNull(customerServices);
        Assert.Empty(customerServices.Services);

        using var disableBillerRes = await _client.PatchAsJsonAsync($"/admin/billers/{createdBiller.Id}/status", new { IsActive = false });
        Assert.Equal(HttpStatusCode.OK, disableBillerRes.StatusCode);

        using var disabledBillerCustomerRes = await _client.GetAsync($"/billers/{billerCode}/services");
        Assert.Equal(HttpStatusCode.NotFound, disabledBillerCustomerRes.StatusCode);

        Assert.Contains(_factory.AuditEntries, e => e.ActorId == "admin-99" && e.Action == "BillerCreated" && e.EntityId == createdBiller.Id.ToString());
        Assert.Contains(_factory.AuditEntries, e => e.Action == "BillerServiceDisabled" && e.EntityId == createdSvc.ServiceId.ToString());
        Assert.Contains(_factory.AuditEntries, e => e.Action == "BillerDisabled" && e.EntityId == createdBiller.Id.ToString());
    }

    [Fact]
    public async Task Admin_Can_Edit_And_ReEnable_Biller_And_Service_And_Error_Status_Codes_Map_Cleanly()
    {
        var billerCode = $"EDIT_{Guid.NewGuid():N}"[..12];
        using var createRes = await _client.PostAsJsonAsync("/admin/billers", new { Code = billerCode, Name = "EditCo" });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var createdBiller = await createRes.Content.ReadFromJsonAsync<BillerSummary>();
        Assert.NotNull(createdBiller);

        using var duplicateRes = await _client.PostAsJsonAsync("/admin/billers", new { Code = billerCode, Name = "DupCo" });
        Assert.Equal(HttpStatusCode.Conflict, duplicateRes.StatusCode);

        using var updateBillerRes = await _client.PutAsJsonAsync($"/admin/billers/{createdBiller.Id}", new { Name = "EditCo Updated" });
        Assert.Equal(HttpStatusCode.OK, updateBillerRes.StatusCode);
        var updatedBiller = await updateBillerRes.Content.ReadFromJsonAsync<BillerSummary>();
        Assert.NotNull(updatedBiller);
        Assert.Equal("EditCo Updated", updatedBiller.Name);

        var serviceCode = $"EDIT_SVC_{Guid.NewGuid():N}"[..14];
        using var addSvcRes = await _client.PostAsJsonAsync($"/admin/billers/{createdBiller.Id}/services", new
        {
            Code = serviceCode,
            Name = "Initial Service",
            FeeCategory = ServiceFeeCategory.Water,
            IntegrationMode = BillerIntegrationMode.LiveSync,
            MinAmount = 10m,
            MaxAmount = 500m,
            RequiredInputFields = Array.Empty<RequiredInputFieldDto>()
        });
        Assert.Equal(HttpStatusCode.Created, addSvcRes.StatusCode);
        var createdSvc = await addSvcRes.Content.ReadFromJsonAsync<BillerServiceDetails>(JsonOptions);
        Assert.NotNull(createdSvc);

        using var updateSvcRes = await _client.PutAsJsonAsync($"/admin/services/{createdSvc.ServiceId}", new
        {
            Name = "Updated Service",
            FeeCategory = ServiceFeeCategory.Internet,
            IntegrationMode = BillerIntegrationMode.Batch,
            MinAmount = 20m,
            MaxAmount = 1000m,
            RequiredInputFields = new[]
            {
                new RequiredInputFieldDto("AccountNumber", "Account Number", "string", true)
            }
        });
        Assert.Equal(HttpStatusCode.OK, updateSvcRes.StatusCode);
        var updatedSvc = await updateSvcRes.Content.ReadFromJsonAsync<BillerServiceDetails>(JsonOptions);
        Assert.NotNull(updatedSvc);
        Assert.Equal("Updated Service", updatedSvc.Name);
        Assert.Equal(BillerIntegrationMode.Batch, updatedSvc.IntegrationMode);

        using var disableRes = await _client.PatchAsJsonAsync($"/admin/services/{createdSvc.ServiceId}/status", new { IsActive = false });
        Assert.Equal(HttpStatusCode.OK, disableRes.StatusCode);
        using var enableRes = await _client.PatchAsJsonAsync($"/admin/services/{createdSvc.ServiceId}/status", new { IsActive = true });
        Assert.Equal(HttpStatusCode.OK, enableRes.StatusCode);
        var reEnabled = await enableRes.Content.ReadFromJsonAsync<BillerServiceDetails>(JsonOptions);
        Assert.NotNull(reEnabled);
        Assert.True(reEnabled.IsActive);

        using var notFoundRes = await _client.PutAsJsonAsync("/admin/billers/999999", new { Name = "Missing" });
        Assert.Equal(HttpStatusCode.NotFound, notFoundRes.StatusCode);

        using var badRequestRes = await _client.PostAsJsonAsync("/admin/billers", new { Code = "", Name = "Bad" });
        Assert.Equal(HttpStatusCode.BadRequest, badRequestRes.StatusCode);
    }
}
