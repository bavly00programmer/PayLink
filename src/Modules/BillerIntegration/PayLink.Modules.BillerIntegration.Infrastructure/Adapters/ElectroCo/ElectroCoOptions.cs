namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

public sealed class ElectroCoOptions
{
    public const string SectionName = "BillerIntegration:ElectroCo";

    public string BaseUrl { get; set; } = "http://localhost:5101";

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    public string SigningSecret { get; set; } = "dev-electroco-v2-secret";
}
