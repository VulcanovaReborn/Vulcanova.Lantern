using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Errors;

namespace Vulcanova.Lantern.Pages;

public sealed class ErrorsModel(ErrorStore store, TimeZoneInfo zone) : PageModel
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    public IReadOnlyList<(string Name, IReadOnlyList<ErrorGroup> Errors)> Groups { get; } = store.GetAll()
        .GroupBy(x => x.IsCrash)
        .OrderByDescending(x => x.Key)
        .Select(x => (x.Key ? "Awarie" : "Pozostałe błędy", (IReadOnlyList<ErrorGroup>)x.ToArray()))
        .ToArray();

    public static string GetPlace(ErrorGroup error) =>
        error.Details.Split('\n')
            .Select(x => x.Trim())
            .Where(x => x.StartsWith("at "))
            .OrderByDescending(x => x.StartsWith("at Vulcanova."))
            .FirstOrDefault() ?? "";

    public static string GetNewestVersion(ErrorGroup error)
    {
        var newest = error.AppVersions.MaxBy(x => Version.TryParse(x.Version, out var version) ? version : new Version());

        return newest == null ? "" : $"{GetPlatformName(newest.Platform)}, aplikacja {newest.Version}";
    }

    public static string GetPlatformName(string platform) => platform == "ios" ? "iOS" : "Android";

    public string Format(DateTime utc) => Format(utc, zone);

    public static string Format(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, zone).ToString("d MMM yyyy, HH:mm", Polish);
}
