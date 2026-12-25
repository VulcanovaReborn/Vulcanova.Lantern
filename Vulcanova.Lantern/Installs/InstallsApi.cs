namespace Vulcanova.Lantern.Installs;

public static class InstallsApi
{
    public const string Path = "/api/installs";

    private const int MaxRequestSize = 1024;

    public static void MapInstallsApi(this IEndpointRouteBuilder routes) =>
        routes.MapPost(Path, (InstallReport report, InstallStore store) =>
        {
            var isValid = report.Id != Guid.Empty
                && ReportFormat.IsValidSource(report.Platform, report.OsVersion, report.AppVersion);

            if (!isValid)
            {
                return Results.BadRequest();
            }

            store.Record(report.Id, report.Platform!, report.OsVersion!, report.AppVersion!);

            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxRequestSize));
}

public sealed record InstallReport(Guid Id, string? Platform, string? OsVersion, string? AppVersion);
