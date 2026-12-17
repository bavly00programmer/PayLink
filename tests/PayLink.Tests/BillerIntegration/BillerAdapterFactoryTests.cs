using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;

namespace PayLink.Tests.BillerIntegration;

public sealed class BillerAdapterFactoryTests
{
    private sealed class StubBillerAdapter(string billerCode) : IBillerAdapter
    {
        public string BillerCode { get; } = billerCode;

        public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new BillInquiryResult(BillerOutcome.Success, 100m));

        public Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new BillerResult(BillerOutcome.Success, BillerTransactionId: "TX-1"));
    }

    [Fact]
    public void Resolve_Returns_Matching_Adapter_Case_Insensitively()
    {
        var electro = new StubBillerAdapter("ELECTROCO");
        var factory = new BillerAdapterFactory([electro]);

        var resolved = factory.Resolve("electroco");

        Assert.Same(electro, resolved);
    }

    [Fact]
    public void Resolve_Throws_For_Unknown_Biller_Code()
    {
        var factory = new BillerAdapterFactory([new StubBillerAdapter("ELECTROCO")]);

        Assert.Throws<BillerAdapterNotFoundException>(() => factory.Resolve("UNKNOWN"));
    }

    [Fact]
    public void AddBillerIntegrationModule_Registers_AquaCo_And_ElectroCo_From_Configuration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:PayLink"] = "Server=(localdb)\\mssqllocaldb;Database=PayLink;Trusted_Connection=True;",
                ["BillerIntegration:UseLiveAdapters"] = "true",
                ["BillerIntegration:ElectroCo:BaseUrl"] = "http://localhost:5101",
                ["BillerIntegration:AquaCo:BaseUrl"] = "http://localhost:5102"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddBillerIntegrationModule(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IBillerAdapterFactory>();

        Assert.IsType<ElectroCoV2Adapter>(factory.Resolve("ELECTROCO"));
        Assert.IsType<AquaCoAdapter>(factory.Resolve("AQUACO"));
        Assert.IsType<TopUpNetAdapter>(factory.Resolve("TOPUPNET"));
        Assert.Contains(scope.ServiceProvider.GetServices<IBillerPaymentStatusReader>(), r => r is ElectroCoV2Adapter);
        Assert.Contains(scope.ServiceProvider.GetServices<IBillerPaymentStatusReader>(), r => r is TopUpNetAdapter);
    }
}
