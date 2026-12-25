using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Vulcanova.Lantern.Accounts;

public static class AdminSession
{
    private const string StampClaim = "stamp";

    public static Task SignInAdminAsync(this HttpContext context, Admin admin) =>
        context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, admin.Id.ToString()),
            new Claim(ClaimTypes.Name, admin.Name),
            new Claim(StampClaim, admin.SessionStamp)
        ], CookieAuthenticationDefaults.AuthenticationScheme)));

    public static Admin? GetAdmin(this HttpContext context) => GetAdmin(context, context.User);

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        if (GetAdmin(context.HttpContext, context.Principal) == null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    private static Admin? GetAdmin(HttpContext context, ClaimsPrincipal? principal)
    {
        if (!Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
        {
            return null;
        }

        var admin = context.RequestServices.GetRequiredService<AdminStore>().Find(id);

        return admin?.SessionStamp == principal!.FindFirstValue(StampClaim) ? admin : null;
    }
}
