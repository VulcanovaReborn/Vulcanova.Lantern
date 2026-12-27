using System.Security.Cryptography;
using System.Text;
using LiteDB;

namespace Vulcanova.Lantern.Errors;

public sealed class ErrorStore
{
    public const int MaxGroups = 500;
    public const int MaxInstalls = 200;

    private const int MaxVersions = 30;

    private static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    private readonly ILiteCollection<ErrorGroup> _errors;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();

    public ErrorStore(LiteDatabase database, TimeProvider time)
    {
        _time = time;
        _errors = database.GetCollection<ErrorGroup>("errors");
        _errors.EnsureIndex(x => x.LastSeenAt);
    }

    public IReadOnlyList<ErrorGroup> GetAll()
    {
        var oldest = _time.GetUtcNow().UtcDateTime - Retention;

        return _errors.Find(x => x.LastSeenAt >= oldest).OrderByDescending(x => x.LastSeenAt).ToArray();
    }

    public ErrorGroup? Find(string id) => _errors.FindById(id);

    public void Delete(string id)
    {
        lock (_lock)
        {
            _errors.Delete(id);
        }
    }

    public void Record(bool isCrash, string type, string details, string platform, string osVersion, string appVersion,
        Guid? installId = null)
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var id = GetId(isCrash, type, details);
            var group = _errors.FindById(id);

            if (group == null)
            {
                MakeRoom(now);
                group = new ErrorGroup { Id = id, IsCrash = isCrash, Type = type, Details = details, FirstSeenAt = now };
            }

            group.LastSeenAt = now;
            group.Count++;
            AddVersion(group.AppVersions, platform, appVersion);
            AddVersion(group.OsVersions, platform, osVersion);

            if (installId is { } install)
            {
                AddInstall(group.Installs, install, now);
            }

            _errors.Upsert(group);
        }
    }

    private void MakeRoom(DateTime now)
    {
        var oldest = now - Retention;
        _errors.DeleteMany(x => x.LastSeenAt < oldest);

        if (_errors.Count() >= MaxGroups && _errors.Query().OrderBy(x => x.LastSeenAt).FirstOrDefault() is { } forgotten)
        {
            _errors.Delete(forgotten.Id);
        }
    }

    private static void AddVersion(List<ErrorVersion> versions, string platform, string name)
    {
        var version = versions.Find(x => x.Platform == platform && x.Version == name);

        if (version == null)
        {
            if (versions.Count >= MaxVersions)
            {
                return;
            }

            version = new ErrorVersion { Platform = platform, Version = name };
            versions.Add(version);
        }

        version.Count++;
    }

    private static void AddInstall(List<ErrorInstall> installs, Guid id, DateTime now)
    {
        var install = installs.Find(x => x.InstallId == id);

        if (install == null)
        {
            if (installs.Count >= MaxInstalls)
            {
                installs.Remove(installs.MinBy(x => x.LastSeenAt)!);
            }

            install = new ErrorInstall { InstallId = id };
            installs.Add(install);
        }

        install.LastSeenAt = now;
        install.Count++;
    }

    private static string GetId(bool isCrash, string type, string details) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{isCrash}\n{type}\n{details}")).AsSpan(0, 12));
}
