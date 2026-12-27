using System.Globalization;

namespace Vulcanova.Lantern.Installs;

public sealed record InstallFilter
{
    public const string NoAccount = "_none";
    public const string UnknownBackends = "_unknown";
    public const string SeenDay = "day";
    public const string SeenWeek = "week";
    public const string SeenMonth = "month";
    public const string NotSeenMonth = "inactive";

    private const CompareOptions SearchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    public string? Text { get; init; }
    public string? System { get; init; }
    public string? AppVersion { get; init; }
    public string? Backend { get; init; }
    public string? Seen { get; init; }
    public bool WithErrors { get; init; }
    public bool WithNote { get; init; }

    public bool IsEmpty => this == new InstallFilter();

    public static string GetSystem(Install install) => $"{install.Platform}-{install.OsVersion}";

    public bool Matches(Install install, string? note, bool hasErrors, DateTime now) =>
        MatchesText(install, note)
        && (System is null || System == GetSystem(install))
        && (AppVersion is null || AppVersion == install.AppVersion)
        && MatchesBackend(install.Backends)
        && MatchesSeen(now - install.LastSeenAt)
        && (!WithErrors || hasErrors)
        && (!WithNote || note is not null);

    private bool MatchesText(Install install, string? note) =>
        Text is null || Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => Contains(install.Id.ToString(), word) || Contains(note ?? "", word));

    private bool MatchesBackend(List<string>? backends) => Backend switch
    {
        null => true,
        NoAccount => backends is { Count: 0 },
        UnknownBackends => backends is null,
        _ => backends?.Contains(Backend) == true
    };

    private bool MatchesSeen(TimeSpan age) => Seen switch
    {
        SeenDay => age < InstallStore.Day,
        SeenWeek => age < InstallStore.Week,
        SeenMonth => age < InstallStore.Month,
        NotSeenMonth => age >= InstallStore.Month,
        _ => true
    };

    private static bool Contains(string text, string word) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, word, SearchOptions) >= 0;
}
