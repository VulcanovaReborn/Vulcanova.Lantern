using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace Vulcanova.Lantern.Notices;

public sealed class NoticeForm : IValidatableObject
{
    private const string VersionPattern = @"^\d{1,6}(\.\d{1,6}){0,3}$";
    private const string VersionError = "Wersja to liczby oddzielone kropkami, np. 1.2.0.";

    public NoticeLevel Level { get; set; }

    [Required(ErrorMessage = "Podaj tytuł.")]
    [StringLength(80, ErrorMessage = "Tytuł może mieć najwyżej 80 znaków.")]
    public string? TitlePl { get; set; }

    [StringLength(80, ErrorMessage = "Tytuł może mieć najwyżej 80 znaków.")]
    public string? TitleEn { get; set; }

    [Required(ErrorMessage = "Podaj treść.")]
    [StringLength(400, ErrorMessage = "Treść może mieć najwyżej 400 znaków.")]
    public string? SummaryPl { get; set => field = NormalizeLines(value); }

    [StringLength(400, ErrorMessage = "Treść może mieć najwyżej 400 znaków.")]
    public string? SummaryEn { get; set => field = NormalizeLines(value); }

    [StringLength(20000, ErrorMessage = "Szczegóły mogą mieć najwyżej 20 000 znaków.")]
    public string? DetailsPl { get; set => field = NormalizeLines(value); }

    [StringLength(20000, ErrorMessage = "Szczegóły mogą mieć najwyżej 20 000 znaków.")]
    public string? DetailsEn { get; set => field = NormalizeLines(value); }

    [StringLength(2000, ErrorMessage = "Link jest za długi.")]
    public string? Link { get; set; }

    public bool CanDismiss { get; set; } = true;
    public bool IsPublished { get; set; }

    [DisplayFormat(DataFormatString = "{0:yyyy-MM-ddTHH:mm}", ApplyFormatInEditMode = true)]
    public DateTime? StartsAt { get; set; }

    [DisplayFormat(DataFormatString = "{0:yyyy-MM-ddTHH:mm}", ApplyFormatInEditMode = true)]
    public DateTime? EndsAt { get; set; }

    [RegularExpression(VersionPattern, ErrorMessage = VersionError)]
    public string? AppFrom { get; set; }

    [RegularExpression(VersionPattern, ErrorMessage = VersionError)]
    public string? AppTo { get; set; }

    public bool OnIos { get; set; }

    [RegularExpression(VersionPattern, ErrorMessage = VersionError)]
    public string? IosFrom { get; set; }

    [RegularExpression(VersionPattern, ErrorMessage = VersionError)]
    public string? IosTo { get; set; }

    public bool OnAndroid { get; set; }

    [RegularExpression(VersionPattern, ErrorMessage = VersionError)]
    public string? AndroidFrom { get; set; }

    [RegularExpression(VersionPattern, ErrorMessage = VersionError)]
    public string? AndroidTo { get; set; }

    public List<string> Registers { get; set; } = [];

    public static NoticeForm From(Notice notice, TimeZoneInfo zone)
    {
        var ios = notice.Platforms.Find(x => x.Name == "ios");
        var android = notice.Platforms.Find(x => x.Name == "android");

        return new NoticeForm
        {
            Level = notice.Level,
            TitlePl = notice.Title.Pl,
            TitleEn = notice.Title.En,
            SummaryPl = notice.Summary.Pl,
            SummaryEn = notice.Summary.En,
            DetailsPl = notice.Details.Pl,
            DetailsEn = notice.Details.En,
            Link = notice.Link,
            CanDismiss = notice.CanDismiss,
            IsPublished = notice.IsPublished,
            StartsAt = ToLocal(notice.StartsAt, zone),
            EndsAt = ToLocal(notice.EndsAt, zone),
            AppFrom = notice.AppVersion.From,
            AppTo = notice.AppVersion.To,
            OnIos = ios != null,
            IosFrom = ios?.From,
            IosTo = ios?.To,
            OnAndroid = android != null,
            AndroidFrom = android?.From,
            AndroidTo = android?.To,
            Registers = [.. notice.Registers]
        };
    }

    public void ApplyTo(Notice notice, TimeZoneInfo zone)
    {
        notice.Level = Level;
        notice.Title = new LocalizedText { Pl = Clean(TitlePl), En = Clean(TitleEn) };
        notice.Summary = new LocalizedText { Pl = Clean(SummaryPl), En = Clean(SummaryEn) };
        notice.Details = new LocalizedText { Pl = Clean(DetailsPl), En = Clean(DetailsEn) };
        notice.Link = Clean(Link);
        notice.CanDismiss = CanDismiss;
        notice.IsPublished = IsPublished;
        notice.StartsAt = ToUtc(StartsAt, zone);
        notice.EndsAt = ToUtc(EndsAt, zone);
        notice.AppVersion = new VersionRange { From = AppFrom, To = AppTo };
        notice.Platforms = [];
        notice.Registers = [.. Registers.Distinct()];

        if (OnIos)
        {
            notice.Platforms.Add(new PlatformTarget { Name = "ios", From = IosFrom, To = IosTo });
        }

        if (OnAndroid)
        {
            notice.Platforms.Add(new PlatformTarget { Name = "android", From = AndroidFrom, To = AndroidTo });
        }
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!string.IsNullOrWhiteSpace(Link)
            && !(Uri.TryCreate(Link.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is ("https" or "http")))
        {
            yield return new ValidationResult("Link musi zaczynać się od https://.", [nameof(Link)]);
        }

        if (!string.IsNullOrWhiteSpace(Link) && !string.IsNullOrWhiteSpace($"{DetailsPl}{DetailsEn}"))
        {
            yield return new ValidationResult("Dotknięcie karty otwiera albo link, albo szczegóły. Zostaw jedno z nich.", [nameof(Link)]);
        }

        if (EndsAt <= StartsAt)
        {
            yield return new ValidationResult("Koniec musi być później niż początek.", [nameof(EndsAt)]);
        }

        var zone = context.GetRequiredService<TimeZoneInfo>();

        foreach (var (value, name) in new[] { (StartsAt, nameof(StartsAt)), (EndsAt, nameof(EndsAt)) })
        {
            if (value is { } time && zone.IsInvalidTime(DateTime.SpecifyKind(time, DateTimeKind.Unspecified)))
            {
                yield return new ValidationResult("Ta godzina nie istnieje z powodu zmiany czasu.", [name]);
            }
        }

        foreach (var (isSelected, from, to, name) in new[]
                 {
                     (OnIos, IosFrom, IosTo, nameof(OnIos)),
                     (OnAndroid, AndroidFrom, AndroidTo, nameof(OnAndroid))
                 })
        {
            if (!isSelected && (from != null || to != null))
            {
                yield return new ValidationResult("Zaznacz system, dla którego podajesz wersje.", [name]);
            }
        }

        foreach (var (from, to, name) in new[]
                 {
                     (AppFrom, AppTo, nameof(AppTo)),
                     (IosFrom, IosTo, nameof(IosTo)),
                     (AndroidFrom, AndroidTo, nameof(AndroidTo))
                 })
        {
            if (from != null && to != null && Compare(from, to) > 0)
            {
                yield return new ValidationResult("Najwyższa wersja nie może być niższa niż najniższa.", [name]);
            }
        }

        var known = context.GetRequiredService<Microsoft.Extensions.Options.IOptions<LanternOptions>>().Value.Registers;

        if (Registers.Exists(x => !known.ContainsKey(x)))
        {
            yield return new ValidationResult("Nieznany dziennik.", [nameof(Registers)]);
        }
    }

    private static int Compare(string first, string second)
    {
        var a = Parse(first);
        var b = Parse(second);

        return a.Zip(b).Take(second.Split('.').Length).Select(x => x.First.CompareTo(x.Second)).FirstOrDefault(x => x != 0);

        static int[] Parse(string version)
        {
            var parts = version.Split('.').Select(x => int.TryParse(x, CultureInfo.InvariantCulture, out var part) ? part : 0);

            return parts.Concat(Enumerable.Repeat(0, 4)).Take(4).ToArray();
        }
    }

    private static string? NormalizeLines(string? text) => text?.ReplaceLineEndings("\n");

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static DateTime? ToLocal(DateTime? utc, TimeZoneInfo zone) =>
        utc is { } time ? TimeZoneInfo.ConvertTimeFromUtc(time, zone) : null;

    private static DateTime? ToUtc(DateTime? local, TimeZoneInfo zone) =>
        local is { } time ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), zone) : null;
}
