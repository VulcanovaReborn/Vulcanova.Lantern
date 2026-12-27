namespace Vulcanova.Lantern.Errors;

public sealed class ErrorGroup
{
    public string Id { get; set; } = "";
    public bool IsCrash { get; set; }
    public string Type { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public int Count { get; set; }
    public List<ErrorVersion> AppVersions { get; set; } = [];
    public List<ErrorVersion> OsVersions { get; set; } = [];
    public List<ErrorInstall> Installs { get; set; } = [];
}

public sealed class ErrorInstall
{
    public Guid InstallId { get; set; }
    public DateTime LastSeenAt { get; set; }
    public int Count { get; set; }
}

public sealed class ErrorVersion
{
    public string Platform { get; set; } = "";
    public string Version { get; set; } = "";
    public int Count { get; set; }
}
