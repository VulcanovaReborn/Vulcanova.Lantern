using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Accounts;

namespace Vulcanova.Lantern.Pages;

public sealed class LoginModel(AdminStore admins) : PageModel
{
    [BindProperty]
    public string? Name { get; set; }

    [BindProperty]
    public string? Password { get; set; }

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (admins.Authenticate(Name ?? "", Password ?? "") is not { } admin)
        {
            ModelState.AddModelError("", "Nieprawidłowa nazwa lub hasło.");
            return Page();
        }

        await HttpContext.SignInAdminAsync(admin);

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToPage("/Index");
    }
}
