using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;

namespace Vulcanova.Lantern.Pages;

public sealed class ErrorModel(ErrorStore store, InstallStore installs, TimeZoneInfo zone) : PageModel
{
    public ErrorGroup Report { get; private set; } = new();
    public IReadOnlyDictionary<Guid, string> Notes { get; private set; } = new Dictionary<Guid, string>();

    public IActionResult OnGet(string id)
    {
        if (store.Find(id) is not { } report)
        {
            return NotFound();
        }

        Report = report;
        Notes = installs.GetNotes();

        return Page();
    }

    public IActionResult OnPost(string id)
    {
        store.Delete(id);
        TempData["Message"] = "Usunięto błąd.";

        return RedirectToPage("/Errors");
    }

    public string Format(DateTime utc) => ErrorsModel.Format(utc, zone);
}
