using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Api.DependencyInjection;
using PayLink.Api.Integrations;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Tests.Api;

public sealed class Section26FeeCalculatorTests
{
    [Theory]
    [InlineData(ServiceFeeCategory.Electricity, 50.00, 2.50)]
    [InlineData(ServiceFeeCategory.Electricity, 350.00, 2.50)]
    [InlineData(ServiceFeeCategory.Water, 120.00, 2.50)]
    public async Task Electricity_And_Water_Return_Fixed_2_50_Fee(
        ServiceFeeCategory category,
        decimal billAmount,
        decimal expectedFee)
    {
        var reader = new StubCatalogReader(CreateService(1, "ELECTROCO", category));
        var calculator = new CategoryAndPromotionFeeCalculator(
            reader,
            Options.Create(new FeePromotionOptions()),
            TimeProvider.System);

        var fee = await calculator.CalculateFeeAsync(1, billAmount);

        Assert.Equal(expectedFee, fee);
    }

    [Theory]
    [InlineData(20.00, 1.00)]   // 0.30 -> floor 1.00
    [InlineData(50.00, 1.00)]   // 0.75 -> floor 1.00
    [InlineData(66.67, 1.00)]   // 1.00005 -> 1.00
    [InlineData(67.00, 1.01)]   // 1.005 -> 1.01 (AwayFromZero)
    [InlineData(200.00, 3.00)]  // 3.00
    public async Task MobileTopUp_Returns_OnePointFive_Percent_Rounded_AwayFromZero_With_1_00_Floor(
        decimal billAmount,
        decimal expectedFee)
    {
        var reader = new StubCatalogReader(CreateService(2, "TOPUPNET", ServiceFeeCategory.MobileTopUp));
        var calculator = new CategoryAndPromotionFeeCalculator(
            reader,
            Options.Create(new FeePromotionOptions()),
            TimeProvider.System);

        var fee = await calculator.CalculateFeeAsync(2, billAmount);

        Assert.Equal(expectedFee, fee);
    }

    [Theory]
    [InlineData(50.00, 2.00)]
    [InlineData(200.00, 2.00)]
    [InlineData(200.01, 4.00)]
    [InlineData(500.00, 4.00)]
    public async Task Internet_Returns_Tiered_Fee_2_00_UpTo_200_And_4_00_Above(
        decimal billAmount,
        decimal expectedFee)
    {
        var reader = new StubCatalogReader(CreateService(3, "NETCO", ServiceFeeCategory.Internet));
        var calculator = new CategoryAndPromotionFeeCalculator(
            reader,
            Options.Create(new FeePromotionOptions()),
            TimeProvider.System);

        var fee = await calculator.CalculateFeeAsync(3, billAmount);

        Assert.Equal(expectedFee, fee);
    }

    [Fact]
    public async Task Active_Promotion_Window_Waives_Fee_To_Zero()
    {
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var reader = new StubCatalogReader(CreateService(1, "ELECTROCO", ServiceFeeCategory.Electricity));
        var options = Options.Create(new FeePromotionOptions
        {
            Promotions =
            [
                new FeePromotionWindow
                {
                    BillerCode = "ELECTROCO",
                    StartUtc = now.AddHours(-1),
                    EndUtc = now.AddHours(1)
                }
            ]
        });
        var calculator = new CategoryAndPromotionFeeCalculator(reader, options, new FixedTimeProvider(now));

        var fee = await calculator.CalculateFeeAsync(1, 350.00m);

        Assert.Equal(0.00m, fee);
    }

    [Fact]
    public async Task Expired_Or_Upcoming_Promotion_Window_Applies_Normal_Category_Fee()
    {
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var reader = new StubCatalogReader(CreateService(1, "ELECTROCO", ServiceFeeCategory.Electricity));
        var options = Options.Create(new FeePromotionOptions
        {
            Promotions =
            [
                new FeePromotionWindow
                {
                    BillerCode = "ELECTROCO",
                    StartUtc = now.AddDays(-2),
                    EndUtc = now.AddDays(-1)
                },
                new FeePromotionWindow
                {
                    BillerCode = "ELECTROCO",
                    StartUtc = now.AddDays(1),
                    EndUtc = now.AddDays(2)
                }
            ]
        });
        var calculator = new CategoryAndPromotionFeeCalculator(reader, options, new FixedTimeProvider(now));

        var fee = await calculator.CalculateFeeAsync(1, 350.00m);

        Assert.Equal(2.50m, fee);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Fact]
    public void AddPayLinkModules_Resolves_Section26_When_Live_And_Allows_Override()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:PayLink"] = "Server=localhost;Database=PayLinkTest;Trusted_Connection=True;",
                ["BillerIntegration:UseLiveAdapters"] = "true"
            })
            .Build();

        var defaultServices = new ServiceCollection();
        defaultServices.AddPayLinkModules(config);
        using var defaultProvider = defaultServices.BuildServiceProvider();
        using var defaultScope = defaultProvider.CreateScope();
        Assert.IsType<CategoryAndPromotionFeeCalculator>(defaultScope.ServiceProvider.GetRequiredService<IFeeCalculator>());

        var overriddenServices = new ServiceCollection();
        overriddenServices.AddSingleton<IFeeCalculator, DefaultFeeCalculator>();
        overriddenServices.AddPayLinkModules(config);
        using var overriddenProvider = overriddenServices.BuildServiceProvider();
        Assert.IsType<DefaultFeeCalculator>(overriddenProvider.GetRequiredService<IFeeCalculator>());
    }

    [Fact]
    public async Task Fee_rates_and_agent_commission_percentage_bind_from_configuration()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:PayLink"] = "Server=localhost;Database=PayLinkTest;Trusted_Connection=True;",
                ["BillerIntegration:UseLiveAdapters"] = "true",
                ["FeesAndCommissions:ElectricityFixedFee"] = "4.50",
                ["FeesAndCommissions:WaterFixedFee"] = "3.75",
                ["FeesAndCommissions:MobileTopUpPercentage"] = "0.02",
                ["FeesAndCommissions:MobileTopUpMinimumFee"] = "1.25",
                ["FeesAndCommissions:InternetTierThreshold"] = "150.00",
                ["FeesAndCommissions:InternetLowTierFee"] = "2.50",
                ["FeesAndCommissions:InternetHighTierFee"] = "5.50",
                ["FeesAndCommissions:AgentCommissionPercentage"] = "0.25"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddPayLinkModules(config);
        services.AddSingleton<IBillerCatalogReader>(new StubCatalogReader(
            CreateService(1, "ELECTROCO", ServiceFeeCategory.Electricity),
            CreateService(2, "AQUACO", ServiceFeeCategory.Water),
            CreateService(3, "TOPUPNET", ServiceFeeCategory.MobileTopUp),
            CreateService(4, "NETCO", ServiceFeeCategory.Internet)));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var feeCalculator = scope.ServiceProvider.GetRequiredService<IFeeCalculator>();
        Assert.Equal(4.50m, await feeCalculator.CalculateFeeAsync(1, 100m));
        Assert.Equal(3.75m, await feeCalculator.CalculateFeeAsync(2, 100m));
        Assert.Equal(1.25m, await feeCalculator.CalculateFeeAsync(3, 50m));
        Assert.Equal(4.00m, await feeCalculator.CalculateFeeAsync(3, 200m));
        Assert.Equal(2.50m, await feeCalculator.CalculateFeeAsync(4, 150m));
        Assert.Equal(5.50m, await feeCalculator.CalculateFeeAsync(4, 151m));

        var configuredOptions = scope.ServiceProvider.GetRequiredService<PayLink.Modules.FeesAndCommissions.Domain.Fees.FeesAndCommissionsOptions>();
        Assert.Equal(0.25m, configuredOptions.AgentCommissionPercentage);
    }

    private static BillerServiceDetails CreateService(int serviceId, string billerCode, ServiceFeeCategory category)
        => new(
            serviceId,
            1,
            billerCode,
            billerCode,
            true,
            $"{billerCode}_SVC",
            $"{billerCode} Service",
            category,
            BillerIntegrationMode.LiveSync,
            10m,
            10000m,
            true,
            []);

    private sealed class StubCatalogReader(params BillerServiceDetails[] services) : IBillerCatalogReader
    {
        private readonly Dictionary<int, BillerServiceDetails> _byId = services.ToDictionary(s => s.ServiceId);

        public Task<IReadOnlyList<BillerSummary>> GetActiveBillersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BillerSummary>>([]);

        public Task<BillerWithServices?> GetActiveServicesByBillerCodeAsync(string billerCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerWithServices?>(null);

        public Task<BillerServiceDetails?> GetServiceByIdAsync(int serviceId, CancellationToken cancellationToken = default)
            => Task.FromResult(_byId.GetValueOrDefault(serviceId));

        public Task<BillerServiceDetails?> GetServiceByCodeAsync(string serviceCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(null);
    }
}
