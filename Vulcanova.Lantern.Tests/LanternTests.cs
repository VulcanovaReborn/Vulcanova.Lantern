using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Vulcanova.Lantern.Accounts;
using Vulcanova.Lantern.Notices;

namespace Vulcanova.Lantern.Tests;

public sealed class LanternTests : IDisposable
{
    private const string AdminPassword = "test-password-123";

    private const string MetricsToken = "metrics-token";

    private readonly string _directory = Directory.CreateTempSubdirectory("lantern").FullName;
    private readonly WebApplicationFactory<Program> _app;

    public LanternTests()
    {
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseSetting("Lantern:DataDirectory", _directory).UseSetting("Lantern:MetricsToken", MetricsToken));
    }

    public void Dispose()
    {
        _app.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/notices")]
    [InlineData("/settings")]
    public async Task PanelRequiresSigningIn(string path)
    {
        var response = await CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task ApiListsOnlyActiveNoticesFromMostImportant()
    {
        var now = DateTime.UtcNow;
        Save("info");
        Save("critical", x => x.Level = NoticeLevel.Critical);
        Save("draft", x => x.IsPublished = false);
        Save("planned", x => x.StartsAt = now.AddHours(1));
        Save("ended", x => x.EndsAt = now.AddHours(-1));
        Save("running", x => (x.Level, x.StartsAt, x.EndsAt) = (NoticeLevel.Warning, now.AddHours(-1), now.AddHours(1)));

        var notices = await GetNoticesAsync();

        Assert.Equal(["critical", "running", "info"], notices.Select(x => (string)x!["title"]!["pl"]!));
        Assert.Equal("warning", (string)notices[1]!["level"]!);
        Assert.EndsWith("Z", (string)notices[1]!["endsAt"]!);
    }

    [Fact]
    public async Task OneTimePasswordHasToBeChanged()
    {
        using var client = CreateClient();
        await SignInAsync(client, Admins.SetGeneratedPassword(Admins.FindByName("admin")!));

        var response = await client.GetAsync("/");
        Assert.Equal("/settings", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task ChangingPasswordEndsOtherSessions()
    {
        using var first = await CreateSignedInClientAsync();
        using var second = CreateClient();
        await SignInAsync(second, AdminPassword);

        var response = await PostAsync(first, "/settings", "/settings?handler=Password",
            ("current", AdminPassword), ("password", "another-password-456"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await second.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task WrongPasswordIsRejectedAndRepeatedAttemptsAreBlocked()
    {
        using var client = CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 11; i++)
        {
            statuses.Add((await SignInAsync(client, "wrong")).StatusCode);
        }

        Assert.All(statuses.Take(10), x => Assert.Equal(HttpStatusCode.OK, x));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    [Fact]
    public async Task SavedNoticeReachesApiAndCanBeDeleted()
    {
        using var client = await CreateSignedInClientAsync();

        var saved = await PostAsync(client, "/notices", "/notices",
            ("Form.Level", "Critical"), ("Form.TitlePl", " Aktualizacja "), ("Form.SummaryPl", new string('a', 199) + "\r\n" + new string('b', 200)),
            ("Form.DetailsPl", "**Ważne** [sklep](https://example.com) [zły](javascript:alert(1)) <script>x</script> ![o](https://example.com/a.png)"),
            ("Form.CanDismiss", "false"), ("Form.IsPublished", "true"),
            ("Form.StartsAt", "2026-07-01T12:00"), ("Form.AppTo", "1.2"),
            ("Form.OnIos", "true"), ("Form.IosFrom", "16"), ("Form.Registers", "librus"));

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var notice = Store.GetAll().Single();
        Assert.Equal(new DateTime(2026, 7, 1, 10, 0, 0), notice.StartsAt);
        Assert.Equal(DateTimeKind.Utc, notice.StartsAt!.Value.Kind);

        notice.StartsAt = null;
        Store.Save(notice);
        var json = (await GetNoticesAsync()).Single()!;
        Assert.Equal("Aktualizacja", (string)json["title"]!["pl"]!);
        Assert.False((bool)json["canDismiss"]!);
        Assert.Equal("1.2", (string)json["audience"]!["appVersion"]!["to"]!);
        Assert.Equal("""[{"name":"ios","from":"16","to":null}]""", json["audience"]!["platforms"]!.ToJsonString());
        Assert.Equal("""["librus"]""", json["audience"]!["registers"]!.ToJsonString());

        var details = (string)json["details"]!["pl"]!;
        Assert.Contains("<strong>Ważne</strong>", details);
        Assert.Contains("href=\"https://example.com\"", details);
        Assert.DoesNotContain("javascript", details);
        Assert.DoesNotContain("<script", details);
        Assert.DoesNotContain("<img", details);

        await PostAsync(client, $"/notices/{notice.Id}", $"/notices/{notice.Id}?handler=Delete");
        Assert.Empty(await GetNoticesAsync());
    }

    [Theory]
    [InlineData("Form.TitlePl", "")]
    [InlineData("Form.Link", "javascript:alert(1)")]
    [InlineData("Form.EndsAt", "2026-07-01T11:00")]
    [InlineData("Form.EndsAt", "2027-03-28T02:30")]
    [InlineData("Form.AppFrom", "2.0")]
    [InlineData("Form.AppTo", "1.x")]
    [InlineData("Form.IosFrom", "16")]
    [InlineData("Form.Registers", "unknown")]
    public async Task InvalidNoticeIsNotSaved(string field, string value)
    {
        using var client = await CreateSignedInClientAsync();
        var fields = new Dictionary<string, string>
        {
            ["Form.TitlePl"] = "Tytuł", ["Form.SummaryPl"] = "Treść", ["Form.StartsAt"] = "2026-07-01T12:00", ["Form.AppTo"] = "1.10",
            [field] = value
        };

        var response = await PostAsync(client, "/notices", "/notices", [.. fields.Select(x => (x.Key, x.Value))]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(Store.GetAll());
    }

    [Fact]
    public async Task EditingKeepsEveryField()
    {
        Save("full", x =>
        {
            x.Title.En = "English";
            x.EndsAt = new DateTime(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            x.AppVersion.From = "1.0";
            x.Platforms = [new PlatformTarget { Name = "android", To = "14" }];
            x.Registers = ["librus", "usos"];
            x.CanDismiss = false;
        });
        var before = (await GetNoticesAsync()).ToJsonString();
        using var client = await CreateSignedInClientAsync();
        var path = $"/notices/{Store.GetAll().Single().Id}";
        var html = await client.GetStringAsync(path);

        var response = await PostAsync(client, path, path, [.. ReadForm(html)]);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(before, (await GetNoticesAsync()).ToJsonString());
    }

    [Fact]
    public async Task InstallsAreCountedOnceAndExposedAsMetrics()
    {
        Save("active");
        using var client = CreateClient();
        var id = Guid.NewGuid();

        foreach (var (install, version) in new[] { (id, "1.0.0"), (id, "1.1.0"), (Guid.NewGuid(), "1.1.0") })
        {
            var response = await client.PostAsJsonAsync("/api/installs",
                new { id = install, platform = "ios", osVersion = "26", appVersion = version });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/metrics")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MetricsToken);
        var metrics = await client.GetStringAsync("/metrics");
        Assert.Contains("lantern_active_installs{window=\"1d\"} 2\n", metrics);
        Assert.Contains("lantern_known_installs 2\n", metrics);
        Assert.Contains("lantern_active_installs_by_app_version{platform=\"ios\",version=\"1.1.0\"} 2\n", metrics);
        Assert.DoesNotContain("1.0.0", metrics);
        Assert.Contains("lantern_notices{status=\"active\"} 1\n", metrics);
    }

    [Theory]
    [InlineData("windows", "26", "1.0")]
    [InlineData("ios", "26\"} 1", "1.0")]
    [InlineData("ios", "26", "1.0\n")]
    [InlineData("ios", "26", null)]
    public async Task InvalidInstallIsRejected(string platform, string osVersion, string? appVersion)
    {
        var response = await CreateClient().PostAsJsonAsync("/api/installs",
            new { id = Guid.NewGuid(), platform, osVersion, appVersion });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private NoticeStore Store => _app.Services.GetRequiredService<NoticeStore>();

    private AdminStore Admins => _app.Services.GetRequiredService<AdminStore>();

    private HttpClient CreateClient() => _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private void Save(string title, Action<Notice>? change = null)
    {
        var notice = new Notice { IsPublished = true, CreatedAt = DateTime.UtcNow, Title = { Pl = title }, Summary = { Pl = title } };
        change?.Invoke(notice);
        Store.Save(notice);
    }

    private async Task<JsonArray> GetNoticesAsync() =>
        JsonNode.Parse(await CreateClient().GetStringAsync("/api/notices"))!["notices"]!.AsArray();

    private async Task<HttpClient> CreateSignedInClientAsync()
    {
        var client = CreateClient();
        Admins.SetPassword(Admins.FindByName("admin")!, AdminPassword);
        await SignInAsync(client, AdminPassword);

        return client;
    }

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, string password) =>
        PostAsync(client, "/login", "/login", ("Name", "admin"), ("Password", password));

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string formPath, string path,
        params (string Key, string Value)[] fields)
    {
        var html = await client.GetStringAsync(formPath);
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(path, new FormUrlEncodedContent(fields
            .Where(x => x.Key != "__RequestVerificationToken")
            .Select(x => KeyValuePair.Create(x.Key, x.Value))
            .Append(KeyValuePair.Create("__RequestVerificationToken", token))));
    }

    private static IEnumerable<(string, string)> ReadForm(string html)
    {
        var form = Regex.Match(html, "<form method=\"post\" class=\"editor\".*?</form>", RegexOptions.Singleline).Value;

        foreach (Match input in Regex.Matches(form, "<input[^>]*>"))
        {
            var name = Regex.Match(input.Value, "name=\"([^\"]+)\"").Groups[1].Value;
            var isUnchecked = input.Value.Contains("type=\"checkbox\"") && !input.Value.Contains("checked");

            if (name.Length > 0 && !isUnchecked)
            {
                yield return (name, WebUtility.HtmlDecode(Regex.Match(input.Value, "value=\"([^\"]*)\"").Groups[1].Value));
            }
        }

        foreach (Match area in Regex.Matches(form, "<textarea[^>]*name=\"([^\"]+)\"[^>]*>(.*?)</textarea>", RegexOptions.Singleline))
        {
            yield return (area.Groups[1].Value, WebUtility.HtmlDecode(area.Groups[2].Value));
        }

        yield return ("Form.Level", Regex.Match(form, "<option[^>]*selected[^>]*value=\"(\\w+)\"|<option[^>]*value=\"(\\w+)\"[^>]*selected")
            .Groups.Values.Skip(1).First(x => x.Success).Value);
    }
}
