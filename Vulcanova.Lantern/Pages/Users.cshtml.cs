using Microsoft.AspNetCore.Mvc.RazorPages;
using Vulcanova.Lantern.Installs;

namespace Vulcanova.Lantern.Pages;

public sealed class UsersModel(InstallStore installs) : PageModel
{
    public InstallStatistics Statistics { get; } = installs.GetStatistics();
}
