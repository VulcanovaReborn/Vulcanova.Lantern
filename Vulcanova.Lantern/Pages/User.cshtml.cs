using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;

namespace Vulcanova.Lantern.Pages;

public sealed class UserModel(InstallStore installs, ErrorStore errors, TimeZoneInfo zone) : PageModel
{
    public Guid Id { get; private set; }
    public Install? Install { get; private set; }
    public IReadOnlyList<ErrorGroup> Errors { get; private set; } = [];

    public IActionResult OnGet(Guid id)
    {
        Id = id;
        Install = installs.Find(id);
        Errors = errors.GetAll().Where(x => x.Installs.Any(install => install.InstallId == id)).ToArray();

        return Install == null && Errors.Count == 0 ? NotFound() : Page();
    }

    public string Format(DateTime utc) => ErrorsModel.Format(utc, zone);
}
