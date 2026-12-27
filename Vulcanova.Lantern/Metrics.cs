using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;
using Vulcanova.Lantern.Notices;

namespace Vulcanova.Lantern;

public static class Metrics
{
    private const string ContentType = "text/plain; version=0.0.4; charset=utf-8";

    public static void MapMetrics(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/metrics", (HttpRequest request, IOptions<LanternOptions> options, InstallStore installs,
            NoticeStore notices, ErrorStore errors, TimeProvider time) =>
        {
            if (string.IsNullOrWhiteSpace(options.Value.MetricsToken))
            {
                return Results.NotFound();
            }

            return IsAuthorized(request, options.Value.MetricsToken)
                ? Results.Text(Write(installs.GetStatistics(), notices.GetAll(), errors.GetAll(), time.GetUtcNow().UtcDateTime),
                    ContentType)
                : Results.Unauthorized();
        }).AllowAnonymous();

    private static bool IsAuthorized(HttpRequest request, string token) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString())),
            SHA256.HashData(Encoding.UTF8.GetBytes($"Bearer {token}")));

    private static string Write(InstallStatistics installs, IReadOnlyList<Notice> notices, IReadOnlyList<ErrorGroup> errors,
        DateTime now)
    {
        var text = new StringBuilder();

        AddGauge("lantern_active_installs", "Installs seen within the window.",
        [
            ("window=\"1d\"", installs.Day),
            ("window=\"7d\"", installs.Week),
            ("window=\"30d\"", installs.Month)
        ]);
        AddGauge("lantern_known_installs", "Installs seen within the last year.", [("", installs.Year)]);
        Add("lantern_installs_total", "counter", "Installs ever registered.", [("", installs.Registered)]);
        AddGauge("lantern_active_installs_by_app_version", "Installs seen within 30 days by app version.",
            installs.ByAppVersion.Select(x => ($"platform=\"{x.Platform}\",version=\"{x.Version}\"", x.Count)));
        AddGauge("lantern_active_installs_by_os_version", "Installs seen within 30 days by system version.",
            installs.ByOsVersion.Select(x => ($"platform=\"{x.Platform}\",version=\"{x.Version}\"", x.Count)));
        AddGauge("lantern_active_installs_by_backend", "Installs seen within 30 days by used backend.",
            installs.ByBackend.Select(x => ($"backend=\"{x.Backend}\"", x.Count)));
        AddGauge("lantern_notices", "Notices by status.",
            Enum.GetValues<NoticeStatus>().Select(status =>
                ($"status=\"{status.ToString().ToLowerInvariant()}\"", notices.Count(x => x.GetStatus(now) == status))));

        var errorKinds = new[] { (Labels: "kind=\"crash\"", IsCrash: true), (Labels: "kind=\"error\"", IsCrash: false) };
        AddGauge("lantern_errors", "Different errors kept in the panel.",
            errorKinds.Select(kind => (kind.Labels, errors.Count(x => x.IsCrash == kind.IsCrash))));
        AddGauge("lantern_error_reports", "Reports of the errors kept in the panel.",
            errorKinds.Select(kind => (kind.Labels, errors.Where(x => x.IsCrash == kind.IsCrash).Sum(x => x.Count))));

        return text.ToString();

        void AddGauge(string name, string help, IEnumerable<(string Labels, int Value)> samples) =>
            Add(name, "gauge", help, samples);

        void Add(string name, string type, string help, IEnumerable<(string Labels, int Value)> samples)
        {
            text.Append($"# HELP {name} {help}\n# TYPE {name} {type}\n");

            foreach (var (labels, value) in samples)
            {
                text.Append(labels.Length == 0 ? $"{name} {value}\n" : $"{name}{{{labels}}} {value}\n");
            }
        }
    }
}
