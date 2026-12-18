namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;

public sealed class TopUpNetOptions
{
    public const string SectionName = "BillerIntegration:TopUpNet";

    public string BaseUrl { get; set; } = "http://localhost:5103";

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    public string CallbackSecret { get; set; } = string.Empty;
}
