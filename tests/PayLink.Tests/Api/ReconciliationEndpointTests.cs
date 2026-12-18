using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Modules.Reconciliation.Application.Reconciliation;
using PayLink.Modules.Reconciliation.Domain.Reconciliation;
using PayLink.Modules.Reconciliation.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class ReconciliationEndpointTests : IClassFixture<ReconciliationApiFactory>
{
    private readonly ReconciliationApiFactory _factory;

    public ReconciliationEndpointTests(ReconciliationApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task List_jobs_requires_admin_role()
    {
        await _factory.ResetDatabasesAsync();
        using var anonClient = _factory.CreateClient();
        using var anonResponse = await anonClient.GetAsync("/admin/reconciliation/jobs");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);

        using var customerClient = _factory.CreateRoleClient("Customer", "cust-1");
        using var customerResponse = await customerClient.GetAsync("/admin/reconciliation/jobs");
        Assert.Equal(HttpStatusCode.Forbidden, customerResponse.StatusCode);
    }

    [Fact]
    public async Task List_jobs_returns_recent_jobs_newest_first()
    {
        await _factory.ResetDatabasesAsync();
        var olderTime = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
        var newerTime = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

        var olderJob = SettlementJob.Create(1, new DateOnly(2026, 12, 17), "old.csv",
            "ExternalPaymentReference,Amount\nPAY-1,10.00", olderTime);
        var newerJob = SettlementJob.Create(2, new DateOnly(2026, 12, 18), "new.csv",
            "ExternalPaymentReference,Amount\nPAY-2,20.00", newerTime);
        newerJob.Complete(newerJob.Id);

        await _factory.SeedJobsAsync(olderJob, newerJob);

        using var client = _factory.CreateRoleClient("Admin", "admin-1");
        using var response = await client.GetAsync("/admin/reconciliation/jobs");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var jobs = await response.Content.ReadFromJsonAsync<List<SettlementJobSummaryDto>>();
        Assert.NotNull(jobs);
        Assert.Equal(2, jobs.Count);
        Assert.Equal(newerJob.Id, jobs[0].Id);
        Assert.Equal("new.csv", jobs[0].FileName);
        Assert.Equal(2, jobs[0].BillerServiceId);
        Assert.Equal(new DateOnly(2026, 12, 18), jobs[0].SettlementDate);
        Assert.Equal("Completed", jobs[0].Status);
        Assert.Equal(newerJob.Id, jobs[0].ReportId);

        Assert.Equal(olderJob.Id, jobs[1].Id);
        Assert.Equal("Pending", jobs[1].Status);
        Assert.Null(jobs[1].ReportId);
    }
}

public sealed class ReconciliationApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _accountsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _auditConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _reconciliationConnection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _accountsConnection.Open();
        _auditConnection.Open();
        _feesConnection.Open();
        _paymentsConnection.Open();
        _reconciliationConnection.Open();

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<AccountsDbContext>(services, _accountsConnection);
            ReplaceDbContext<AuditDbContext>(services, _auditConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);
            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);
            ReplaceDbContext<ReconciliationDbContext>(services, _reconciliationConnection);

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            }).AddScheme<AuthenticationSchemeOptions, ReconciliationTestAuthHandler>("Test", _ => { });
        });
    }

    public HttpClient CreateRoleClient(string role, string userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        client.DefaultRequestHeaders.Add("X-Test-UserId", userId);
        return client;
    }

    public async Task ResetDatabasesAsync()
    {
        using var scope = Services.CreateScope();
        DbContext[] contexts =
        [
            scope.ServiceProvider.GetRequiredService<AccountsDbContext>(),
            scope.ServiceProvider.GetRequiredService<AuditDbContext>(),
            scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>(),
            scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>(),
            scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>()
        ];
        foreach (var db in contexts)
        {
            await db.Database.EnsureDeletedAsync();
            await db.Database.EnsureCreatedAsync();
        }
    }

    public async Task SeedJobsAsync(params SettlementJob[] jobs)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        db.Jobs.AddRange(jobs);
        await db.SaveChangesAsync();
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, SqliteConnection connection)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<TContext>)
                        || d.ServiceType == typeof(IDbContextOptionsConfiguration<TContext>))
            .ToList();
        foreach (var d in descriptors) services.Remove(d);
        services.AddDbContext<TContext>(options => options.UseSqlite(connection));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _accountsConnection.Dispose();
            _auditConnection.Dispose();
            _feesConnection.Dispose();
            _paymentsConnection.Dispose();
            _reconciliationConnection.Dispose();
        }
    }
}

internal sealed class ReconciliationTestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Role", out var roleValues))
            return Task.FromResult(AuthenticateResult.NoResult());

        var userId = Request.Headers.TryGetValue("X-Test-UserId", out var userValues)
            ? userValues.ToString()
            : "admin";
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, roleValues.ToString())
        };
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}
