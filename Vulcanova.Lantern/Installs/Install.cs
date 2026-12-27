namespace Vulcanova.Lantern.Installs;

public sealed class Install
{
    public Guid Id { get; set; }
    public string Platform { get; set; } = "";
    public string OsVersion { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public List<string>? Backends { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
}
