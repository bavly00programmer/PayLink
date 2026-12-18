using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.FeesAndCommissions.Application.Services;
using PayLink.Modules.FeesAndCommissions.Domain.Commissions;
using PayLink.Modules.FeesAndCommissions.Domain.Fees;
using PayLink.Modules.FeesAndCommissions.Domain.Promotions;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Tests.PaymentProcessing;

namespace PayLink.Tests.FeesAndCommissions;

public sealed class FeesAndCommissionsIntegrationTests
{
    [Fact]
    public async Task Active_biller_promotion_waives_fee_inside_its_time_window_only()
    {
        await using var fixture = await FeeFixture.CreateAsync();
        var starts = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var ends = starts.AddDays(5);
        await fixture.Service.CreatePromotionAsync(new PromotionRequest(10, "Winter", starts, ends));

        var active = await fixture.Service.CalculateFeeAsync(new FeeCalculationRequest(10, FeeServiceCategory.Internet, 350m, starts));
        var expired = await fixture.Service.CalculateFeeAsync(new FeeCalculationRequest(10, FeeServiceCategory.Internet, 350m, ends));

        Assert.Equal(0m, active.ServiceFee);
        Assert.Equal(350m, active.TotalAmount);
        Assert.True(active.PromotionApplied);
        Assert.Equal("Winter", active.PromotionName);
        Assert.Equal(4m, expired.ServiceFee);
        Assert.False(expired.PromotionApplied);
    }

    [Fact]
    public async Task Disabled_promotion_stops_waiving_the_fee()
    {
        await using var fixture = await FeeFixture.CreateAsync();
        var promotion = await fixture.Service.CreatePromotionAsync(new PromotionRequest(
            11, "Short campaign", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)));

        Assert.True(await fixture.Service.DisablePromotionAsync(promotion.Id));
        var quote = await fixture.Service.CalculateFeeAsync(new FeeCalculationRequest(11, FeeServiceCategory.Water, 42m));

        Assert.False(quote.PromotionApplied);
        Assert.Equal(2.50m, quote.ServiceFee);
        Assert.False(await fixture.Service.DisablePromotionAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Completed_agent_payment_calculates_and_credits_commission_once()
    {
        await using var fixture = await FeeFixture.CreateAsync();
        var repository = new InMemoryPaymentRepository();
        var wallet = new FakeWalletGateway();
        var biller = new FakeBillerGateway(BillerOutcome.Success);
        var paymentService = new PaymentService(repository, new FakeFraudScreening(), wallet, biller, feesAndCommissions: fixture.Service);

        var quote = await fixture.Service.CalculateFeeAsync(new FeeCalculationRequest(10, FeeServiceCategory.MobileTopUp, 200m));

        var payment = await paymentService.InitiateAsync(new InitiatePaymentCommand(
            "customer-1", "idempotency-1", 10, 200m, quote.ServiceFee, AgentId: "agent-9", PromotionApplied: quote.PromotionApplied));
        var retried = await paymentService.InitiateAsync(new InitiatePaymentCommand(
            "customer-1", "idempotency-1", 10, 200m, quote.ServiceFee, AgentId: "agent-9", PromotionApplied: quote.PromotionApplied));
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(3.00m, payment.FeeAmount);
        Assert.Equal(203.00m, wallet.Holds.Single().Amount);
        Assert.Equal(payment.Reference, retried.Reference);
        var award = await fixture.Commissions.GetByPaymentReferenceAsync(payment.Reference);
        Assert.NotNull(award);
        Assert.Equal(1.20m, award.Amount);
        Assert.Equal(CommissionStatus.Credited, award.Status);
        Assert.Single(fixture.CreditPort.Credits);
    }

    [Theory]
    [InlineData(CommissionPaymentOutcome.Failed, false, CommissionDecisionStatus.NotEligible)]
    [InlineData(CommissionPaymentOutcome.Rejected, false, CommissionDecisionStatus.NotEligible)]
    [InlineData(CommissionPaymentOutcome.Completed, true, CommissionDecisionStatus.NotEligible)]
    [InlineData(CommissionPaymentOutcome.Unknown, false, CommissionDecisionStatus.AwaitingOutcome)]
    public async Task Non_completed_or_promotional_payment_does_not_credit_agent(
        CommissionPaymentOutcome outcome, bool promotionApplied, CommissionDecisionStatus expected)
    {
        await using var fixture = await FeeFixture.CreateAsync();
        var result = await fixture.Service.ProcessAgentCommissionAsync(
            new AgentCommissionRequest("agent-1", "PAY-123", 2.50m, outcome, promotionApplied));

        Assert.Equal(expected, result.Status);
        Assert.Equal(0m, result.Amount);
        Assert.Empty(fixture.CreditPort.Credits);
        Assert.False(string.IsNullOrWhiteSpace(result.DecisionReason));
    }

    [Fact]
    public async Task Unknown_payment_can_be_reassessed_after_biller_confirms_completion()
    {
        await using var fixture = await FeeFixture.CreateAsync();
        await fixture.Service.ProcessAgentCommissionAsync(
            new AgentCommissionRequest("agent-1", "PAY-456", 2.50m, CommissionPaymentOutcome.Unknown, false));

        var completed = await fixture.Service.ProcessAgentCommissionAsync(
            new AgentCommissionRequest("agent-1", "PAY-456", 2.50m, CommissionPaymentOutcome.Completed, false));

        Assert.Equal(CommissionDecisionStatus.Credited, completed.Status);
        Assert.Equal(1.00m, completed.Amount);
        Assert.Single(fixture.CreditPort.Credits);
    }

    private sealed class FeeFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly FeesAndCommissionsDbContext _db;
        public EfFeesAndCommissionsRepository Commissions { get; }
        public RecordingCommissionCreditPort CreditPort { get; }
        public FeesAndCommissionsService Service { get; }

        private FeeFixture(SqliteConnection connection, FeesAndCommissionsDbContext db)
        {
            _connection = connection;
            _db = db;
            Commissions = new EfFeesAndCommissionsRepository(db);
            CreditPort = new RecordingCommissionCreditPort();
            Service = new FeesAndCommissionsService(
                new ServiceFeeStrategyResolver([new ElectricityFeeStrategy(), new WaterFeeStrategy(), new MobileTopUpFeeStrategy(), new InternetFeeStrategy()]),
                Commissions,
                Commissions,
                CreditPort,
                new FixedTimeProvider(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero)));
        }

        public static async Task<FeeFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<FeesAndCommissionsDbContext>().UseSqlite(connection).Options;
            var db = new FeesAndCommissionsDbContext(options);
            await db.Database.EnsureCreatedAsync();
            return new FeeFixture(connection, db);
        }

        public async ValueTask DisposeAsync()
        {
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class RecordingCommissionCreditPort : IAgentCommissionCreditPort
    {
        public List<(string AgentId, string PaymentReference, decimal Amount)> Credits { get; } = [];
        public Task CreditAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
        {
            if (Credits.All(x => x.PaymentReference != paymentReference)) Credits.Add((agentId, paymentReference, amount));
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
