namespace Vulcanova.Lantern;

public sealed class LanternOptions
{
    public string DataDirectory { get; set; } = "data";
    public string TimeZone { get; set; } = "Europe/Warsaw";
    public Dictionary<string, string> Registers { get; set; } = [];
    public string? MetricsToken { get; set; }
    public string? ResetPasswordOf { get; set; }
}
