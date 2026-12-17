using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.FraudChecks.Domain.Rules;
using PayLink.Modules.FraudChecks.Infrastructure;

namespace PayLink.Tests.FraudChecks;

public sealed class FraudOptionsConfigurationTests
{
    private static IServiceProvider Build(Dictionary<string, string?> values)
    {
        values["ConnectionStrings:PayLink"] = "Server=localhost;Database=PayLink;";
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = new ServiceCollection();
        services.AddFraudChecksModule(config);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Options_Are_Read_From_Configuration()
    {
        var provider = Build(new()
        {
            ["FraudChecks:MinPayment"] = "10",
            ["FraudChecks:MaxPaymentsPerMinute"] = "3"
        });

        var options = provider.GetRequiredService<FraudOptions>();

        Assert.Equal(10m, options.MinPayment);
        Assert.Equal(3, options.MaxPaymentsPerMinute);
    }

    [Fact]
    public void Missing_Keys_Keep_Their_Default_Values()
    {
        var provider = Build(new());

        var options = provider.GetRequiredService<FraudOptions>();

        Assert.Equal(5m, options.MinPayment);
        Assert.Equal(10_000m, options.MaxPayment);
        Assert.Equal(5_000m, options.BasicDailyLimit);
        Assert.Equal(30_000m, options.VerifiedDailyLimit);
        Assert.Equal(5, options.MaxPaymentsPerMinute);
    }
}