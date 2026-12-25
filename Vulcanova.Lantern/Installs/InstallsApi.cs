using System.Text.RegularExpressions;

namespace Vulcanova.Lantern.Installs;

public static partial class InstallsApi
{
    public const string Path = "/api/installs";

    private const int MaxRequestSize = 1024;

    public static void MapInstallsApi(this IEndpointRouteBuilder routes) =>
        routes.MapPost(Path, (InstallReport report, InstallStore store) =>
        {
            var isValid = report.Id != Guid.Empty
                && report.Platform is ("ios" or "android")
                && OsVersionRegex().IsMatch(report.OsVersion ?? "")
                && AppVersionRegex().IsMatch(report.AppVersion ?? "");

            if (!isValid)
            {
                return Results.BadRequest();
            }

            store.Record(report.Id, report.Platform!, report.OsVersion!, report.AppVersion!);

            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxRequestSize));

    [GeneratedRegex(@"^\d{1,3}\z")]
    private static partial Regex OsVersionRegex();

    [GeneratedRegex(@"^\d{1,4}(\.\d{1,4}){0,3}\z")]
    private static partial Regex AppVersionRegex();
}

public sealed record InstallReport(Guid Id, string? Platform, string? OsVersion, string? AppVersion);
