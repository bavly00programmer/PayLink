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
using PayLink.Api.Endpoints;
using PayLink.Modules.FeesAndCommissions.Domain.Commissions;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class FinancialAnalyticsEndpointTests : IClassFixture<FinancialAnalyticsApiFactory>
{
    private readonly FinancialAnalyticsApiFactory _factory;

    public FinancialAnalyticsEndpointTests(FinancialAnalyticsApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Admin_financial_analytics_returns_daily_totals_commissions_and_failure_rates()
    {
        await _factory.ResetAndSeedAsync();
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        client.DefaultRequestHeaders.Add("X-Test-UserId", "admin-1");

        using var response = await client.GetAsync("/admin/analytics/financial?from=2026-12-18&to=2026-12-18");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var analytics = await response.Content.ReadFromJsonAsync<FinancialAnalytics>();
        Assert.NotNull(analytics);
        Assert.Equal(new DateOnly(2026, 12, 18), analytics.From);
        Assert.Equal(new DateOnly(2026, 12, 18), analytics.To);
        Assert.Equal(2, analytics.PaymentCount);
        Assert.Equal(305.50m, analytics.GrossPaymentVolume);
        Assert.Equal(5.50m, analytics.FeeRevenue);
        Assert.Equal(1.20m, analytics.AgentCommissions);
        Assert.Equal(0.5m, analytics.FailureRate);

        Assert.Equal(2, analytics.ByBiller.Count);
        var biller1 = analytics.ByBiller.Single(b => b.BillerServiceId == 1);
        Assert.Equal(2, biller1.PaymentCount);
        Assert.Equal(1, biller1.FailureCount);
        Assert.Equal(0.5m, biller1.FailureRate);
        Assert.Equal(1, biller1.FailuresByStatus["Timeout"]);

        var biller2 = analytics.ByBiller.Single(b => b.BillerServiceId == 2);
        Assert.Equal(2, biller2.PaymentCount);
        Assert.Equal(1, biller2.FailureCount);
        Assert.Equal(1, biller2.FailuresByStatus["BillerRefusal"]);
    }

    [Fact]
    public async Task Financial_analytics_rejects_inverted_date_range_and_requires_admin_role()
    {
        await _factory.ResetAndSeedAsync();
        using var unauthClient = _factory.CreateClient();
        using var unauthResponse = await unauthClient.GetAsync("/admin/analytics/financial?from=2026-12-18&to=2026-12-18");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        using var badRangeResponse = await adminClient.GetAsync("/admin/analytics/financial?from=2026-12-19&to=2026-12-18");
        Assert.Equal(HttpStatusCode.BadRequest, badRangeResponse.StatusCode);
    }
}

public sealed class FinancialAnalyticsApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _paymentsConnection.Open();
        _feesConnection.Open();

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            }).AddScheme<AuthenticationSchemeOptions, AnalyticsTestAuthHandler>("Test", _ => { });
        });
    }

    public async Task ResetAndSeedAsync()
    {
        using var scope = Services.CreateScope();
        var paymentsDb = scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>();
        var feesDb = scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>();
        await paymentsDb.Database.EnsureDeletedAsync();
        await paymentsDb.Database.EnsureCreatedAsync();
        await feesDb.Database.EnsureDeletedAsync();
        await feesDb.Database.EnsureCreatedAsync();

        var day = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var outsideDay = new DateTimeOffset(2026, 12, 17, 23, 0, 0, TimeSpan.Zero);

        var p1 = CreatePayment("c1", 1, 100.00m, 2.50m, PaymentStatus.Completed, null, day);
        var p2 = CreatePayment("c2", 1, 50.00m, 2.50m, PaymentStatus.Unknown, "Biller timeout", day.AddHours(1));
        var p3 = CreatePayment("c3", 2, 200.00m, 3.00m, PaymentStatus.Completed, null, day.AddHours(2));
        var p4 = CreatePayment("c4", 2, 80.00m, 1.00m, PaymentStatus.Failed, "Biller refused request", day.AddHours(3));
        var pOld = CreatePayment("c5", 1, 999.00m, 5.00m, PaymentStatus.Completed, null, outsideDay);

        var repo = new PayLink.Modules.PaymentProcessing.Infrastructure.Persistence.EfPaymentRepository(paymentsDb);
        foreach (var p in new[] { p1, p2, p3, p4, pOld })
            await repo.AddAsync(p);

        var c1 = AgentCommission.Assess(p3.Reference, "agent-1", 3.00m, AgentPaymentOutcome.Completed, false, day.AddHours(2));
        c1.MarkCredited(day.AddHours(2));
        var cOld = AgentCommission.Assess(pOld.Reference, "agent-1", 5.00m, AgentPaymentOutcome.Completed, false, outsideDay);
        cOld.MarkCredited(outsideDay);

        await feesDb.AgentCommissions.AddRangeAsync(c1, cOld);
        await feesDb.SaveChangesAsync();
    }

    private static Payment CreatePayment(string customerId, int billerServiceId, decimal bill, decimal fee,
        PaymentStatus status, string? failureReason, DateTimeOffset createdAt)
    {
        var payment = Payment.Restore(
            $"PAY-{Guid.NewGuid():N}",
            customerId,
            Guid.NewGuid().ToString("N"),
            billerServiceId,
            bill,
            fee,
            status,
            [new PaymentHistoryEntry(status, createdAt)],
            failureReason: failureReason);
        return payment;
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
            _paymentsConnection.Dispose();
            _feesConnection.Dispose();
        }
    }
}

internal sealed class AnalyticsTestAuthHandler(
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
            : "test-user";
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
