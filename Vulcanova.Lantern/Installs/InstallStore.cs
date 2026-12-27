using LiteDB;

namespace Vulcanova.Lantern.Installs;

public sealed class InstallStore
{
    public static readonly TimeSpan Day = TimeSpan.FromDays(1);
    public static readonly TimeSpan Week = TimeSpan.FromDays(7);
    public static readonly TimeSpan Month = TimeSpan.FromDays(30);

    private const int MaxGroups = 30;

    private static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    private readonly ILiteCollection<Install> _installs;
    private readonly ILiteCollection<InstallCounter> _counters;
    private readonly ILiteCollection<InstallNote> _notes;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private DateTime _lastCleanup;

    public InstallStore(LiteDatabase database, TimeProvider time)
    {
        _time = time;
        _installs = database.GetCollection<Install>("installs");
        _installs.EnsureIndex(x => x.LastSeenAt);
        _counters = database.GetCollection<InstallCounter>("installCounters");
        _notes = database.GetCollection<InstallNote>("installNotes");

        if (_counters.FindById(InstallCounter.SingleId) is null)
        {
            _counters.Insert(new InstallCounter { Registered = _installs.Count() });
        }
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public void Record(Guid id, string platform, string osVersion, string appVersion, IReadOnlyCollection<string>? backends = null)
    {
        lock (_lock)
        {
            RemoveForgotten();

            var known = _installs.FindById(id);
            var install = known ?? new Install { Id = id, FirstSeenAt = Now };
            install.Platform = platform;
            install.OsVersion = osVersion;
            install.AppVersion = appVersion;
            install.Backends = backends?.Distinct().Order(StringComparer.Ordinal).ToList() ?? install.Backends;
            install.LastSeenAt = Now;
            _installs.Upsert(install);

            if (known is null)
            {
                var counter = _counters.FindById(InstallCounter.SingleId);
                counter.Registered++;
                _counters.Update(counter);
            }
        }
    }

    public Install? Find(Guid id) => _installs.FindById(id);

    public string? FindNote(Guid id) => _notes.FindById(id)?.Text;

    public IReadOnlyDictionary<Guid, string> GetNotes() => _notes.FindAll().ToDictionary(x => x.Id, x => x.Text);

    public void SaveNote(Guid id, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            _notes.Delete(id);
        }
        else
        {
            _notes.Upsert(new InstallNote { Id = id, Text = text.Trim(), EditedAt = Now });
        }
    }

    public IReadOnlyList<Install> GetPage(int page, int size) =>
        _installs.Query().OrderByDescending(x => x.LastSeenAt).Skip((page - 1) * size).Limit(size).ToArray();

    public InstallStatistics GetStatistics()
    {
        var now = Now;
        var active = _installs.Find(x => x.LastSeenAt > now - Month).ToArray();

        return new InstallStatistics(
            active.Count(x => x.LastSeenAt > now - Day),
            active.Count(x => x.LastSeenAt > now - Week),
            active.Length,
            _installs.Count(),
            _counters.FindById(InstallCounter.SingleId).Registered,
            Group(active, x => x.AppVersion),
            Group(active, x => x.OsVersion),
            GroupBackends(active));
    }

    private void RemoveForgotten()
    {
        if (Now - _lastCleanup < Day)
        {
            return;
        }

        _lastCleanup = Now;
        var oldest = Now - Retention;

        foreach (var install in _installs.Find(x => x.LastSeenAt < oldest).ToArray())
        {
            _notes.Delete(install.Id);
            _installs.Delete(install.Id);
        }

        foreach (var note in _notes.Find(x => x.EditedAt < oldest).ToArray().Where(x => _installs.FindById(x.Id) is null))
        {
            _notes.Delete(note.Id);
        }
    }

    private static InstallGroup[] Group(Install[] installs, Func<Install, string> getVersion)
    {
        var groups = installs
            .GroupBy(x => (x.Platform, Version: getVersion(x)))
            .Select(x => new InstallGroup(x.Key.Platform, x.Key.Version, x.Count()))
            .OrderByDescending(x => x.Count)
            .ToArray();

        var others = groups.Skip(MaxGroups)
            .GroupBy(x => x.Platform)
            .Select(x => new InstallGroup(x.Key, "other", x.Sum(group => group.Count)));

        return [.. groups.Take(MaxGroups), .. others];
    }

    private static BackendGroup[] GroupBackends(Install[] installs)
    {
        var groups = installs
            .SelectMany(x => x.Backends ?? [])
            .CountBy(x => x)
            .Select(x => new BackendGroup(x.Key, x.Value))
            .OrderByDescending(x => x.Count)
            .ToArray();

        return groups.Length <= MaxGroups
            ? groups
            : [.. groups.Take(MaxGroups), new BackendGroup(ReportFormat.OtherBackends, groups.Skip(MaxGroups).Sum(x => x.Count))];
    }
}

public sealed record InstallStatistics(
    int Day,
    int Week,
    int Month,
    int Year,
    int Registered,
    IReadOnlyList<InstallGroup> ByAppVersion,
    IReadOnlyList<InstallGroup> ByOsVersion,
    IReadOnlyList<BackendGroup> ByBackend);

public sealed record BackendGroup(string Backend, int Count);

public sealed record InstallGroup(string Platform, string Version, int Count);
