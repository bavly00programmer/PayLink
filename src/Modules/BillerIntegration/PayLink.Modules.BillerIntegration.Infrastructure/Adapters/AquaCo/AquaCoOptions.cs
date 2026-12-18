namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;

public sealed class AquaCoOptions
{
    public const string SectionName = "BillerIntegration:AquaCo";

    public string BaseUrl { get; set; } = "http://localhost:5102";

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
