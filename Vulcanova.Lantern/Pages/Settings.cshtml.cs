using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Accounts;

namespace Vulcanova.Lantern.Pages;

public sealed class SettingsModel(AdminStore admins) : PageModel
{
    public const int MinPasswordLength = 12;

    private const int MaxPasswordLength = 200;
    private const int MaxNameLength = 40;

    public Admin Current { get; private set; } = null!;
    public IReadOnlyList<Admin> Admins => admins.GetAll();
    public string? GeneratedFor { get; private set; }
    public string? GeneratedPassword { get; private set; }

    public override void OnPageHandlerExecuting(PageHandlerExecutingContext context) => Current = HttpContext.GetAdmin()!;

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostPasswordAsync(string? current, string? password)
    {
        if (!admins.Verify(Current, current ?? ""))
        {
            return Fail("Obecne hasło jest nieprawidłowe.");
        }

        if (password is not { Length: >= MinPasswordLength and <= MaxPasswordLength })
        {
            return Fail($"Nowe hasło musi mieć co najmniej {MinPasswordLength} znaków.");
        }

        if (password == current)
        {
            return Fail("Nowe hasło musi być inne niż obecne.");
        }

        admins.SetPassword(Current, password);
        await HttpContext.SignInAdminAsync(Current);
        TempData["Message"] = "Zmieniono hasło.";

        return RedirectToPage("/Index");
    }

    public IActionResult OnPostAdd(string? name)
    {
        if (Current.MustChangePassword)
        {
            return RedirectToPage();
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength)
        {
            return Fail("Podaj nazwę konta.");
        }

        if (admins.Create(name) is not { } password)
        {
            return Fail("Takie konto już istnieje.");
        }

        GeneratedFor = name.Trim();
        GeneratedPassword = password;

        return Page();
    }

    public IActionResult OnPostRemove(Guid id)
    {
        if (!Current.MustChangePassword && id != Current.Id && admins.Delete(id))
        {
            TempData["Message"] = "Usunięto konto.";
        }

        return RedirectToPage();
    }

    private PageResult Fail(string error)
    {
        ModelState.AddModelError("", error);

        return Page();
    }
}
