using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;

namespace Vulcanova.Lantern.Pages;

public sealed class UserModel(InstallStore installs, ErrorStore errors, TimeZoneInfo zone) : PageModel
{
    public Guid Id { get; private set; }
    public Install? Install { get; private set; }
    public string? Note { get; private set; }
    public IReadOnlyList<ErrorGroup> Errors { get; private set; } = [];

    public IActionResult OnGet(Guid id) => Load(id) ? Page() : NotFound();

    public IActionResult OnPost(Guid id, string? note)
    {
        note = note?.ReplaceLineEndings("\n");

        if (!Load(id))
        {
            return NotFound();
        }

        if (note?.Length > InstallNote.MaxLength)
        {
            return BadRequest();
        }

        installs.SaveNote(id, note);
        TempData["Message"] = "Zapisano notatkę.";

        return RedirectToPage(new { id });
    }

    private bool Load(Guid id)
    {
        Id = id;
        Install = installs.Find(id);
        Note = installs.FindNote(id);
        Errors = errors.GetAll().Where(x => x.Installs.Any(install => install.InstallId == id)).ToArray();

        return Install != null || Errors.Count > 0 || Note != null;
    }

    public string Format(DateTime utc) => ErrorsModel.Format(utc, zone);
}
