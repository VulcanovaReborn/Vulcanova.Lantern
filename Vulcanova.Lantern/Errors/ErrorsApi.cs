using Microsoft.AspNetCore.Mvc;

namespace Vulcanova.Lantern.Errors;

public static class ErrorsApi
{
    public const string Path = "/api/errors";

    private const int MaxRequestSize = 64 * 1024;
    private const int MaxTypeLength = 200;
    private const int MaxDetailsLength = 8000;

    public static void MapErrorsApi(this IEndpointRouteBuilder routes) =>
        routes.MapPost(Path, (ErrorReport report, ErrorStore store) =>
        {
            var isValid = ReportFormat.IsValidSource(report.Platform, report.OsVersion, report.AppVersion)
                && report.InstallId != Guid.Empty
                && !string.IsNullOrWhiteSpace(report.Type) && !string.IsNullOrWhiteSpace(report.Details)
                && report.Type is { Length: <= MaxTypeLength } type && !type.Any(char.IsControl)
                && report.Details is { Length: <= MaxDetailsLength } details && !details.Any(x => char.IsControl(x) && x != '\n');

            if (!isValid)
            {
                return Results.BadRequest();
            }

            store.Record(report.IsCrash, report.Type!, report.Details!, report.Platform!, report.OsVersion!, report.AppVersion!,
                report.InstallId);

            return Results.NoContent();
        })
        .AllowAnonymous()
        .WithMetadata(new RequestSizeLimitAttribute(MaxRequestSize));
}

public sealed record ErrorReport(
    bool IsCrash,
    string? Type,
    string? Details,
    string? Platform,
    string? OsVersion,
    string? AppVersion,
    Guid? InstallId);
