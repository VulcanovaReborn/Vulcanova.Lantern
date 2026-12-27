namespace Vulcanova.Lantern.Installs;

public static class InstallsApi
{
    public const string Path = "/api/installs";

    private const int MaxRequestSize = 2048;

    public static void MapInstallsApi(this IEndpointRouteBuilder routes) =>
        routes.MapPost(Path, (InstallReport report, InstallStore store) =>
        {
            var isValid = report.Id != Guid.Empty
                && ReportFormat.IsValidSource(report.Platform, report.OsVersion, report.AppVersion)
                && ReportFormat.AreValidBackends(report.Backends);

            if (!isValid)
            {
                return Results.BadRequest();
            }

            store.Record(report.Id, report.Platform!, report.OsVersion!, report.AppVersion!, report.Backends!);

            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxRequestSize));
}

public sealed record InstallReport(Guid Id, string? Platform, string? OsVersion, string? AppVersion, string?[]? Backends);
