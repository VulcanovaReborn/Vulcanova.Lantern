namespace Vulcanova.Lantern.Notices;

public static class NoticesApi
{
    public static void MapNoticesApi(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/api/notices", (NoticeStore store, HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-cache";

            return new NoticeListDto(store.GetActive().Select(NoticeDto.From).ToArray());
        }).AllowAnonymous();
}

public sealed record NoticeListDto(IReadOnlyList<NoticeDto> Notices);

public sealed record NoticeDto(
    Guid Id,
    string Level,
    LocalizedText Title,
    LocalizedText Summary,
    LocalizedText? Details,
    string? Link,
    bool CanDismiss,
    DateTime? EndsAt,
    NoticeAudienceDto Audience)
{
    public static NoticeDto From(Notice notice)
    {
        var details = new LocalizedText
        {
            Pl = NoticeMarkdown.ToHtml(notice.Details.Pl),
            En = NoticeMarkdown.ToHtml(notice.Details.En)
        };

        return new NoticeDto(
            notice.Id,
            notice.Level.ToString().ToLowerInvariant(),
            notice.Title,
            notice.Summary,
            details.Pl == null && details.En == null ? null : details,
            notice.Link,
            notice.CanDismiss,
            notice.EndsAt,
            new NoticeAudienceDto(notice.AppVersion, notice.Platforms, notice.Registers));
    }
}

public sealed record NoticeAudienceDto(
    VersionRange AppVersion,
    IReadOnlyList<PlatformTarget> Platforms,
    IReadOnlyList<string> Registers);
