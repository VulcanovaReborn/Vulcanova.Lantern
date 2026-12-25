using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Vulcanova.Lantern.Notices;

namespace Vulcanova.Lantern.Pages;

public sealed class IndexModel(NoticeStore store, TimeProvider time, TimeZoneInfo zone, IOptions<LanternOptions> options) : PageModel
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    public IReadOnlyList<(NoticeStatus Status, IReadOnlyList<Notice> Notices)> Groups { get; private set; } = [];

    public void OnGet() => Groups = store.GetAll()
        .GroupBy(x => x.GetStatus(time.GetUtcNow().UtcDateTime))
        .OrderBy(x => x.Key)
        .Select(x => (x.Key, (IReadOnlyList<Notice>)x.ToArray()))
        .ToArray();

    public static string GetName(NoticeStatus status) => status switch
    {
        NoticeStatus.Active => "Widoczne teraz",
        NoticeStatus.Planned => "Zaplanowane",
        NoticeStatus.Draft => "Szkice",
        _ => "Zakończone"
    };

    public string Describe(Notice notice)
    {
        var parts = new List<string>();

        if (notice.StartsAt is { } start)
        {
            parts.Add($"od {Format(start)}");
        }

        if (notice.EndsAt is { } end)
        {
            parts.Add($"do {Format(end)}");
        }

        AddRange("aplikacja", notice.AppVersion);

        foreach (var platform in notice.Platforms)
        {
            AddRange(platform.Name == "ios" ? "iOS" : "Android", platform, isAlwaysShown: true);
        }

        parts.AddRange(notice.Registers.Select(x => options.Value.Registers.GetValueOrDefault(x, x)));

        return parts.Count == 0 ? "wszyscy, bez terminu" : string.Join(" · ", parts);

        void AddRange(string name, VersionRange range, bool isAlwaysShown = false)
        {
            if (!isAlwaysShown && range.From == null && range.To == null)
            {
                return;
            }

            parts.Add($"{name}{(range.From == null ? "" : $" od {range.From}")}{(range.To == null ? "" : $" do {range.To}")}");
        }
    }

    private string Format(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone).ToString("d MMM yyyy, HH:mm", Polish);
}
