namespace Vulcanova.Lantern.Notices;

public enum NoticeLevel
{
    Info,
    Warning,
    Critical
}

public enum NoticeStatus
{
    Active,
    Planned,
    Draft,
    Ended
}

public sealed class Notice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public NoticeLevel Level { get; set; }
    public LocalizedText Title { get; set; } = new();
    public LocalizedText Summary { get; set; } = new();
    public LocalizedText Details { get; set; } = new();
    public string? Link { get; set; }
    public bool CanDismiss { get; set; } = true;
    public bool IsPublished { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public VersionRange AppVersion { get; set; } = new();
    public List<PlatformTarget> Platforms { get; set; } = [];
    public List<string> Registers { get; set; } = [];

    public NoticeStatus GetStatus(DateTime utcNow)
    {
        if (!IsPublished)
        {
            return NoticeStatus.Draft;
        }

        if (EndsAt <= utcNow)
        {
            return NoticeStatus.Ended;
        }

        return StartsAt > utcNow ? NoticeStatus.Planned : NoticeStatus.Active;
    }
}

public sealed class LocalizedText
{
    public string? Pl { get; set; }
    public string? En { get; set; }
}

public class VersionRange
{
    public string? From { get; set; }
    public string? To { get; set; }
}

public sealed class PlatformTarget : VersionRange
{
    public string Name { get; set; } = "";
}
