namespace PcControl.Service;

public sealed class ServiceOptions
{
    public const string SectionName = "PcControl";

    public string ApiToken { get; set; } = string.Empty;
    public string ApiUrl { get; set; } = "http://127.0.0.1:39751";
    public string AliceWebhookSecret { get; set; } = string.Empty;
    public Dictionary<string, string> AudioAliases { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
