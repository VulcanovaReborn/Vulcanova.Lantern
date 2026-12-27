using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;

namespace Vulcanova.Lantern.Pages;

public sealed class UsersModel(
    InstallStore installs, ErrorStore errors, IOptions<LanternOptions> options, TimeProvider time, TimeZoneInfo zone) : PageModel
{
    public const int PageSize = 50;
    public const string ListId = "lista";

    private const int MaxChoices = 100;

    private Dictionary<Guid, int> _errorCounts = [];
    private IReadOnlyDictionary<Guid, string> _notes = new Dictionary<Guid, string>();

    [BindProperty(SupportsGet = true, Name = "p")]
    public int Number { get; set; } = 1;

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Text { get; set; }

    [BindProperty(SupportsGet = true, Name = "system")]
    public string? OperatingSystem { get; set; }

    [BindProperty(SupportsGet = true, Name = "app")]
    public string? AppVersion { get; set; }

    [BindProperty(SupportsGet = true, Name = "backend")]
    public string? Backend { get; set; }

    [BindProperty(SupportsGet = true, Name = "seen")]
    public string? Seen { get; set; }

    [BindProperty(SupportsGet = true, Name = "errors")]
    public bool WithErrors { get; set; }

    [BindProperty(SupportsGet = true, Name = "note")]
    public bool WithNote { get; set; }

    public int PageCount { get; private set; }
    public int TotalCount { get; private set; }
    public int FoundCount { get; private set; }
    public bool IsFiltered { get; private set; }
    public InstallStatistics Statistics { get; } = installs.GetStatistics();
    public IReadOnlyList<Install> Installs { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Systems { get; private set; } = [];
    public IReadOnlyList<SelectListItem> AppVersions { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Backends { get; private set; } = [];

    public IReadOnlyList<SelectListItem> Activity { get; } =
    [
        new("w ciągu doby", InstallFilter.SeenDay),
        new("w ciągu 7 dni", InstallFilter.SeenWeek),
        new("w ciągu miesiąca", InstallFilter.SeenMonth),
        new("dawniej niż miesiąc temu", InstallFilter.NotSeenMonth)
    ];

    public void OnGet()
    {
        _errorCounts = errors.GetAll().SelectMany(x => x.Installs).CountBy(x => x.InstallId).ToDictionary();
        _notes = installs.GetNotes();

        var all = installs.GetAll();
        TotalCount = all.Count;
        Systems = GetChoices(all.Select(InstallFilter.GetSystem), OperatingSystem, GetSystemName);
        AppVersions = GetChoices(all.Select(x => x.AppVersion), AppVersion, x => x);
        Backends =
        [
            .. GetChoices(all.SelectMany(x => x.Backends ?? []), IsBackendState ? null : Backend, options.Value.GetBackendName),
            new("brak konta", InstallFilter.NoAccount),
            new("brak danych", InstallFilter.UnknownBackends)
        ];

        var filter = new InstallFilter
        {
            Text = Text,
            System = OperatingSystem,
            AppVersion = AppVersion,
            Backend = Backend,
            Seen = Seen,
            WithErrors = WithErrors,
            WithNote = WithNote
        };
        var now = time.GetUtcNow().UtcDateTime;
        var found = all.Where(x => filter.Matches(x, GetNote(x), GetErrorCount(x) > 0, now)).ToArray();

        IsFiltered = !filter.IsEmpty;
        FoundCount = found.Length;
        PageCount = Math.Max(1, (found.Length + PageSize - 1) / PageSize);
        Number = Math.Clamp(Number, 1, PageCount);
        Installs = found.Skip((Number - 1) * PageSize).Take(PageSize).ToArray();
    }

    private bool IsBackendState => Backend is InstallFilter.NoAccount or InstallFilter.UnknownBackends;

    public int GetErrorCount(Install install) => _errorCounts.GetValueOrDefault(install.Id);

    public string? GetNote(Install install) => _notes.GetValueOrDefault(install.Id);

    public string Format(DateTime utc) => ErrorsModel.Format(utc, zone);

    public Dictionary<string, string> GetPageRoute(int number) =>
        new (string Key, string? Value)[]
        {
            ("p", number.ToString()),
            ("q", Text),
            ("system", OperatingSystem),
            ("app", AppVersion),
            ("backend", Backend),
            ("seen", Seen),
            ("errors", WithErrors ? "true" : null),
            ("note", WithNote ? "true" : null)
        }
        .Where(x => x.Value is not null)
        .ToDictionary(x => x.Key, x => x.Value!);

    private static IReadOnlyList<SelectListItem> GetChoices(IEnumerable<string> values, string? selected, Func<string, string> getName)
    {
        var counts = values.CountBy(x => x).ToDictionary();
        var choices = counts.OrderByDescending(x => x.Value).Take(MaxChoices).Select(x => x.Key).ToList();

        if (selected is not null && !choices.Contains(selected))
        {
            choices.Add(selected);
        }

        return choices.Select(x => new SelectListItem($"{getName(x)} ({counts.GetValueOrDefault(x)})", x)).ToArray();
    }

    private static string GetSystemName(string system) =>
        system.Split('-', 2) is [var platform, var version] ? $"{ErrorsModel.GetPlatformName(platform)} {version}" : system;
}
