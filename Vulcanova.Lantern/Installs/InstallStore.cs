using LiteDB;

namespace Vulcanova.Lantern.Installs;

public sealed class InstallStore
{
    public static readonly TimeSpan Day = TimeSpan.FromDays(1);
    public static readonly TimeSpan Week = TimeSpan.FromDays(7);
    public static readonly TimeSpan Month = TimeSpan.FromDays(30);

    private static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    private readonly ILiteCollection<Install> _installs;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private DateTime _lastCleanup;

    public InstallStore(LiteDatabase database, TimeProvider time)
    {
        _time = time;
        _installs = database.GetCollection<Install>("installs");
        _installs.EnsureIndex(x => x.LastSeenAt);
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public void Record(Guid id, string platform, string osVersion, string appVersion)
    {
        lock (_lock)
        {
            RemoveForgotten();

            var install = _installs.FindById(id) ?? new Install { Id = id, FirstSeenAt = Now };
            install.Platform = platform;
            install.OsVersion = osVersion;
            install.AppVersion = appVersion;
            install.LastSeenAt = Now;
            _installs.Upsert(install);
        }
    }

    public InstallStatistics GetStatistics()
    {
        var now = Now;
        var active = _installs.Find(x => x.LastSeenAt > now - Month).ToArray();

        return new InstallStatistics(
            active.Count(x => x.LastSeenAt > now - Day),
            active.Count(x => x.LastSeenAt > now - Week),
            active.Length,
            _installs.Count(),
            Group(active, x => x.AppVersion),
            Group(active, x => x.OsVersion));
    }

    private void RemoveForgotten()
    {
        if (Now - _lastCleanup < Day)
        {
            return;
        }

        _lastCleanup = Now;
        var oldest = Now - Retention;
        _installs.DeleteMany(x => x.LastSeenAt < oldest);
    }

    private static InstallGroup[] Group(Install[] installs, Func<Install, string> getVersion)
    {
        const int maxGroups = 30;

        var groups = installs
            .GroupBy(x => (x.Platform, Version: getVersion(x)))
            .Select(x => new InstallGroup(x.Key.Platform, x.Key.Version, x.Count()))
            .OrderByDescending(x => x.Count)
            .ToArray();

        var others = groups.Skip(maxGroups)
            .GroupBy(x => x.Platform)
            .Select(x => new InstallGroup(x.Key, "other", x.Sum(group => group.Count)));

        return [.. groups.Take(maxGroups), .. others];
    }
}

public sealed record InstallStatistics(
    int Day,
    int Week,
    int Month,
    int Total,
    IReadOnlyList<InstallGroup> ByAppVersion,
    IReadOnlyList<InstallGroup> ByOsVersion);

public sealed record InstallGroup(string Platform, string Version, int Count);
