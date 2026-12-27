using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;

namespace Vulcanova.Lantern.Pages;

public sealed class UsersModel(InstallStore installs, ErrorStore errors, TimeZoneInfo zone) : PageModel
{
    public const int PageSize = 50;

    private Dictionary<Guid, int> _errorCounts = [];
    private IReadOnlyDictionary<Guid, string> _notes = new Dictionary<Guid, string>();

    [BindProperty(SupportsGet = true, Name = "p")]
    public int Number { get; set; } = 1;

    public int PageCount { get; private set; }
    public InstallStatistics Statistics { get; } = installs.GetStatistics();
    public IReadOnlyList<Install> Installs { get; private set; } = [];

    public void OnGet()
    {
        PageCount = Math.Max(1, (Statistics.Year + PageSize - 1) / PageSize);
        Number = Math.Clamp(Number, 1, PageCount);
        Installs = installs.GetPage(Number, PageSize);
        _errorCounts = errors.GetAll().SelectMany(x => x.Installs).CountBy(x => x.InstallId).ToDictionary();
        _notes = installs.GetNotes();
    }

    public int GetErrorCount(Install install) => _errorCounts.GetValueOrDefault(install.Id);

    public string? GetNote(Install install) => _notes.GetValueOrDefault(install.Id);

    public string Format(DateTime utc) => ErrorsModel.Format(utc, zone);
}
