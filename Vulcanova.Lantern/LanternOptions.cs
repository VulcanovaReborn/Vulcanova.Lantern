namespace Vulcanova.Lantern;

public sealed class LanternOptions
{
    public string DataDirectory { get; set; } = "data";
    public string TimeZone { get; set; } = "Europe/Warsaw";
    public Dictionary<string, string> Registers { get; set; } = [];
    public Dictionary<string, string> OtherBackends { get; set; } = [];
    public string? MetricsToken { get; set; }
    public string? ResetPasswordOf { get; set; }

    public string GetBackendName(string id) => Registers.GetValueOrDefault(id) ?? OtherBackends.GetValueOrDefault(id) ?? id;
}
