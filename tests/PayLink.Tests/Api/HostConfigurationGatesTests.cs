using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Tests.PaymentProcessing;

namespace PayLink.Tests.Api;

public sealed class HostConfigurationGatesTests : IClassFixture<PaymentApiFactory>
{
    private readonly PaymentApiFactory _factory;

    public HostConfigurationGatesTests(PaymentApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Host_Gates_Default_To_False_In_Configuration()
    {
        var config = _factory.Services.GetRequiredService<IConfiguration>();

        Assert.Equal("False", config["BillerIntegration:UseLiveAdapters"], ignoreCase: true);
        Assert.Equal("False", config["Database:MigrateOnStartup"], ignoreCase: true);
        Assert.Equal("False", config["Workers:Enabled"], ignoreCase: true);
    }

    [Fact]
    public async Task Host_Boots_Cleanly_With_Gates_Disabled_And_Resolves_Default_FeeCalculator()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var hostedServices = _factory.Services.GetServices<IHostedService>();
        Assert.DoesNotContain(
            hostedServices,
            s => s.GetType().Namespace?.StartsWith("PayLink", StringComparison.Ordinal) == true);

        var feeCalculator = _factory.Services.GetRequiredService<IFeeCalculator>();
        Assert.Equal(2.50m, await feeCalculator.CalculateFeeAsync(1, 100m));
    }

    [Fact]
    public void Live_Biller_Timeouts_Are_Aligned_To_10_Seconds()
    {
        var electro = _factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo.ElectroCoOptions>>().Value;
        var aqua = _factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo.AquaCoOptions>>().Value;
        var topUp = _factory.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet.TopUpNetOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(10), electro.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(10), aqua.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(10), topUp.Timeout);
    }
}
