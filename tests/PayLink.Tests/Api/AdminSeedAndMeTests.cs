using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Api.DependencyInjection;
using PayLink.Api.Endpoints;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.FraudChecks.Infrastructure.Persistence;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Modules.Reconciliation.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class AdminSeedAndMeTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private WebApplicationFactory<Program>? _factory;

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:PayLink", "Server=(localdb)\\mssqllocaldb;Database=PayLinkTests;Trusted_Connection=True;");
            builder.UseSetting("AdminSeed:Email", "admin@paylink.local");
            builder.UseSetting("AdminSeed:Password", "PayLinkAdmin!2026");
            builder.UseSetting("AdminSeed:FullName", "PayLink Administrator");
            builder.UseSetting("AdminSeed:PhoneNumber", "+201000000000");
            builder.UseSetting("Database:MigrateOnStartup", "false");
            builder.ConfigureServices(services =>
            {
                ReplaceDbContext<AccountsDbContext>(services);
                ReplaceDbContext<BillerCatalogDbContext>(services);
                ReplaceDbContext<PaymentProcessingDbContext>(services);
                ReplaceDbContext<BillerIntegrationDbContext>(services);
                ReplaceDbContext<FeesAndCommissionsDbContext>(services);
                ReplaceDbContext<FraudChecksDbContext>(services);
                ReplaceDbContext<NotificationsDbContext>(services);
                ReplaceDbContext<ReconciliationDbContext>(services);
                ReplaceDbContext<AuditDbContext>(services);
            });
        });

        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().Database.EnsureCreatedAsync();
        await AccountSeeder.SeedAdminAsync(scope.ServiceProvider);
        // Call twice to verify idempotency
        await AccountSeeder.SeedAdminAsync(scope.ServiceProvider);
        await AccountSeeder.SeedSampleAccountsAsync(scope.ServiceProvider);
        await AccountSeeder.SeedSampleAccountsAsync(scope.ServiceProvider);
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Seeded_admin_can_log_in_and_accounts_me_returns_Admin_role()
    {
        using var client = _factory!.CreateClient();

        using var loginResp = await client.PostAsJsonAsync(
            "/accounts/login",
            new AccountLoginRequest("admin@paylink.local", "PayLinkAdmin!2026"));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        var loginPayload = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = loginPayload.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var meResp = await client.GetAsync("/accounts/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);

        var me = await meResp.Content.ReadFromJsonAsync<AccountSummaryDto>();
        Assert.NotNull(me);
        Assert.Equal("Admin", me.AccountType);
        Assert.Equal("admin@paylink.local", me.Email);
        Assert.Null(me.VerificationLevel);
    }

    [Fact]
    public async Task SupportEmployee_role_resolves_as_SupportEmployee_in_accounts_me()
    {
        using (var scope = _factory!.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            if (!await roleManager.RoleExistsAsync("SupportEmployee"))
            {
                await roleManager.CreateAsync(new IdentityRole("SupportEmployee"));
            }

            var user = new ApplicationUser
            {
                UserName = "support@paylink.local",
                Email = "support@paylink.local",
                FullName = "Support Agent",
                PhoneNumber = "+201000000002",
                EmailConfirmed = true
            };
            var created = await userManager.CreateAsync(user, "Support!2026");
            Assert.True(created.Succeeded);
            await userManager.AddToRoleAsync(user, "SupportEmployee");
        }

        using var client = _factory.CreateClient();
        using var loginResp = await client.PostAsJsonAsync(
            "/accounts/login",
            new AccountLoginRequest("support@paylink.local", "Support!2026"));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        var loginPayload = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = loginPayload.GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var meResp = await client.GetAsync("/accounts/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);

        var me = await meResp.Content.ReadFromJsonAsync<AccountSummaryDto>();
        Assert.NotNull(me);
        Assert.Equal("SupportEmployee", me.AccountType);
    }

    [Fact]
    public async Task Seeded_support_employee_can_log_in_and_accounts_me_returns_SupportEmployee_role()
    {
        using var client = _factory!.CreateClient();

        using var loginResp = await client.PostAsJsonAsync(
            "/accounts/login",
            new AccountLoginRequest("support1@paylink.local", "PayLinkSupport!2026"));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        var loginPayload = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = loginPayload.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var meResp = await client.GetAsync("/accounts/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);

        var me = await meResp.Content.ReadFromJsonAsync<AccountSummaryDto>();
        Assert.NotNull(me);
        Assert.Equal("SupportEmployee", me.AccountType);
        Assert.Equal("support1@paylink.local", me.Email);
        Assert.Null(me.VerificationLevel);
    }

    private void ReplaceDbContext<TContext>(IServiceCollection services) where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<TContext>>();
        services.AddDbContext<TContext>(options => options.UseSqlite(_connection));
    }
}
