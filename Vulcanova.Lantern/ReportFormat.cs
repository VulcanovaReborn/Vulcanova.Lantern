using System.Text.RegularExpressions;

namespace Vulcanova.Lantern;

public static partial class ReportFormat
{
    public const string OtherBackends = "other";

    private const int MaxBackends = 16;

    public static bool IsValidSource(string? platform, string? osVersion, string? appVersion) =>
        platform is "ios" or "android"
        && OsVersionRegex().IsMatch(osVersion ?? "")
        && AppVersionRegex().IsMatch(appVersion ?? "");

    public static bool AreValidBackends(string?[]? backends) =>
        backends is null || backends.Length <= MaxBackends && backends.All(x => x != OtherBackends && BackendRegex().IsMatch(x ?? ""));

    [GeneratedRegex(@"^[a-z0-9-]{1,32}\z")]
    private static partial Regex BackendRegex();

    [GeneratedRegex(@"^\d{1,3}\z")]
    private static partial Regex OsVersionRegex();

    [GeneratedRegex(@"^\d{1,4}(\.\d{1,4}){0,3}\z")]
    private static partial Regex AppVersionRegex();
}
