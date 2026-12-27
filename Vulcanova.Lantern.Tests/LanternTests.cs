using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using LiteDB;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Vulcanova.Lantern.Accounts;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;
using Vulcanova.Lantern.Notices;
using Vulcanova.Lantern.Pages;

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
    [InlineData("/errors")]
    [InlineData("/users")]
    [InlineData("/users/11111111-1111-1111-1111-111111111111")]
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

        Assert.Equal(["critical", "running", "info"], notices.Select(x => (string)x!["title"]!));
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
            ("Form.Level", "Critical"), ("Form.Title", " Aktualizacja "), ("Form.Summary", new string('a', 199) + "\r\n" + new string('b', 200)),
            ("Form.Details", "**Ważne** [sklep](https://example.com) [zły](javascript:alert(1)) <script>x</script> ![o](https://example.com/a.png)"),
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
        Assert.Equal("Aktualizacja", (string)json["title"]!);
        Assert.False((bool)json["canDismiss"]!);
        Assert.Equal("1.2", (string)json["audience"]!["appVersion"]!["to"]!);
        Assert.Equal("""[{"name":"ios","from":"16","to":null}]""", json["audience"]!["platforms"]!.ToJsonString());
        Assert.Equal("""["librus"]""", json["audience"]!["registers"]!.ToJsonString());

        var details = (string)json["details"]!;
        Assert.Contains("<strong>Ważne</strong>", details);
        Assert.Contains("href=\"https://example.com\"", details);
        Assert.DoesNotContain("javascript", details);
        Assert.DoesNotContain("<script", details);
        Assert.DoesNotContain("<img", details);

        await PostAsync(client, $"/notices/{notice.Id}", $"/notices/{notice.Id}?handler=Delete");
        Assert.Empty(await GetNoticesAsync());
    }

    [Theory]
    [InlineData("Form.Title", "")]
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
            ["Form.Title"] = "Tytuł", ["Form.Summary"] = "Treść", ["Form.StartsAt"] = "2026-07-01T12:00", ["Form.AppTo"] = "1.10",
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
            x.Details = "- a\n- b";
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
        Assert.Contains("# TYPE lantern_installs_total counter\nlantern_installs_total 2\n", metrics);
        Assert.Contains("lantern_active_installs_by_app_version{platform=\"ios\",version=\"1.1.0\"} 2\n", metrics);
        Assert.DoesNotContain("1.0.0", metrics);
        Assert.Contains("lantern_notices{status=\"active\"} 1\n", metrics);
    }

    [Fact]
    public void RegisteredInstallsAreCountedAfterTheyAreForgotten()
    {
        using var database = new LiteDatabase(new MemoryStream());
        database.GetCollection<Install>("installs").Insert(new Install { Id = Guid.NewGuid(), LastSeenAt = DateTime.UtcNow });
        var time = new ShiftedTime();
        var installs = new InstallStore(database, time);
        Assert.Equal(1, installs.GetStatistics().Registered);
        var forgotten = installs.GetAll().Single().Id;
        var uncounted = Guid.NewGuid();
        installs.SaveNote(forgotten, "a");
        installs.SaveNote(uncounted, "a");

        time.Shift = TimeSpan.FromDays(400);
        installs.Record(Guid.NewGuid(), "ios", "26", "1.0.0");

        var statistics = new InstallStore(database, time).GetStatistics();
        Assert.Equal((1, 2), (statistics.Year, statistics.Registered));
        Assert.Null(installs.FindNote(forgotten));
        Assert.Null(installs.FindNote(uncounted));
    }

    [Theory]
    [InlineData("# Nagłówek", "<h1>Nagłówek</h1>")]
    [InlineData("###### Mały", "<h6>Mały</h6>")]
    [InlineData("Nagłówek\n===", "<h1>Nagłówek</h1>")]
    [InlineData("<h1>Nagłówek</h1>", "<h1>Nagłówek</h1>")]
    [InlineData("<H1 onclick=\"x()\" style=\"color:red\">a</H1>", "<h1>a</h1>")]
    [InlineData("a <b>c</b><!-- x --> <img src=x onerror=y>", "<p>a <b>c</b> &lt;img src=x onerror=y&gt;</p>")]
    [InlineData("<p>Żółw &amp; ćma</p>", "<p>Żółw &amp; ćma</p>")]
    [InlineData("<script>x</script>", "&lt;script&gt;x&lt;/script&gt;")]
    [InlineData("<iframe src=\"https://example.com\"></iframe>", "&lt;iframe")]
    [InlineData("~~a~~ H~2~O", "<del>a</del> H<sub>2</sub>O")]
    [InlineData("- [x] a\n- [ ] b", "☑ a</li>")]
    [InlineData("<table>a</table>", "&lt;table&gt;a&lt;/table&gt;")]
    [InlineData("![opis](https://example.com/a.png)", "<a href=\"https://example.com/a.png\">opis</a>")]
    [InlineData("[![opis](https://example.com/a.png)](https://example.com/b)", "<p><a href=\"https://example.com/b\">opis</a></p>")]
    [InlineData("[**![opis](https://example.com/a.png)**](https://example.com/b)", "<strong>opis</strong></a></p>")]
    [InlineData("a\n\n---\n\n<hr>", "<p>────────────</p>\n<p>────────────</p>")]
    [InlineData("`<h1>`", "<code>&lt;h1&gt;</code>")]
    public void MarkdownBecomesSafeHtml(string markdown, string expected)
    {
        var html = NoticeMarkdown.ToHtml(markdown)!;

        Assert.Contains(expected, html);
        Assert.DoesNotMatch("(?i)<(script|iframe|img|input)|<[^>]*(onclick|onerror)", html);
    }

    [Fact]
    public async Task CardKeepsItsTextAndGetsHtmlOnlyWhenFormatted()
    {
        Save("plain", x => x.Summary = "Dziś 5 < 6 & 7\nod 22:00\n\nKoniec");
        Save("formatted", x => x.Summary = "# Ważne\n**teraz**");

        var notices = await GetNoticesAsync();
        var plain = notices.Single(x => (string)x!["title"]! == "plain")!;
        var formatted = notices.Single(x => (string)x!["title"]! == "formatted")!;

        Assert.Null(plain["summaryHtml"]);
        Assert.Equal("# Ważne\n**teraz**", (string)formatted["summary"]!);
        Assert.Equal("<h1>Ważne</h1>\n<p><strong>teraz</strong></p>", (string)formatted["summaryHtml"]!);
    }

    [Fact]
    public async Task PreviewShowsUnsavedText()
    {
        using var client = await CreateSignedInClientAsync();

        var response = await PostAsync(client, "/notices", "/notices?handler=Preview",
            ("Form.Summary", "zwykły"), ("Form.Details", "# Szczegóły"));
        var preview = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

        Assert.Null(preview["summary"]);
        Assert.Equal("<h1>Szczegóły</h1>", (string)preview["details"]!);
        Assert.Empty(Store.GetAll());

        var nested = await PostAsync(client, "/notices", "/notices?handler=Preview", ("Form.Details", new string('>', 5000) + "a"));
        Assert.Equal(HttpStatusCode.BadRequest, nested.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await CreateClient().PostAsync("/notices?handler=Preview", null)).StatusCode);
    }

    [Fact]
    public async Task NoteIsSavedShownAndRemoved()
    {
        var id = Guid.NewGuid();
        Installs.Record(id, "ios", "26", "1.0.0");
        using var client = await CreateSignedInClientAsync();
        var path = $"/users/{id}";

        Assert.Equal(HttpStatusCode.Redirect, (await PostAsync(client, path, path, ("note", " Telefon <Jana>\r\ntester "))).StatusCode);
        Assert.Equal("Telefon <Jana>\ntester", Installs.FindNote(id));

        Installs.Record(id, "ios", "26", "1.1.0");
        Assert.Contains("Telefon &lt;Jana&gt;", await client.GetStringAsync(path));
        Assert.Contains("Telefon &lt;Jana&gt;", await client.GetStringAsync("/users"));

        var tooLong = await PostAsync(client, path, path, ("note", new string('a', InstallNote.MaxLength + 1)));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(client, path, $"/users/{Guid.NewGuid()}", ("note", "a"))).StatusCode);

        await PostAsync(client, path, path, ("note", " "));
        Assert.Null(Installs.FindNote(id));
    }

    [Fact]
    public async Task UsedBackendsAreShownAndCounted()
    {
        var (current, older) = (Guid.NewGuid(), Guid.NewGuid());
        using var client = await CreateSignedInClientAsync();

        foreach (var (id, backends) in new (Guid, string[]?)[]
                 {
                     (older, null), (current, ["usos"]), (current, ["vulcan-token", "librus", "librus"]), (current, null)
                 })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await ReportBackendsAsync(id, backends)).StatusCode);
        }

        Assert.Equal(["librus", "vulcan-token"], Installs.Find(current)!.Backends!);
        Assert.Null(Installs.Find(older)!.Backends);

        foreach (var path in new[] { "/users", $"/users/{current}" })
        {
            Assert.Contains("Librus Synergia, VULCAN (token lub kod QR)", WebUtility.HtmlDecode(await client.GetStringAsync(path)));
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MetricsToken);
        var metrics = await client.GetStringAsync("/metrics");
        Assert.Contains("lantern_active_installs_by_backend{backend=\"librus\"} 1\n", metrics);
        Assert.DoesNotContain("backend=\"usos\"", metrics);

        await ReportBackendsAsync(current, []);
        Assert.Empty(Installs.Find(current)!.Backends!);

        foreach (var invalid in new[] { ["a\"} 1"], ["other"], [""], ["librus\n"], new string[] { null! }, [.. Enumerable.Repeat("a", 17)] })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await ReportBackendsAsync(current, invalid)).StatusCode);
        }
    }

    private Task<HttpResponseMessage> ReportBackendsAsync(Guid id, string[]? backends) =>
        CreateClient().PostAsJsonAsync("/api/installs", new { id, platform = "ios", osVersion = "26", appVersion = "1.0.0", backends });

    private sealed class ShiftedTime : TimeProvider
    {
        public TimeSpan Shift { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Shift;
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

    [Fact]
    public async Task SameErrorsAreGroupedShownAndDeleted()
    {
        const string details = "System.InvalidOperationException\n   at Vulcanova.<Load>d__1.MoveNext()";
        using var client = await CreateSignedInClientAsync();

        foreach (var (isCrash, version) in new[] { (false, "1.0.0"), (false, "1.10.0"), (true, "1.9.0") })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await ReportErrorAsync(isCrash, "System.InvalidOperationException", details, version)).StatusCode);
        }

        var errors = Errors.GetAll();
        Assert.Equal(2, errors.Count);
        var error = errors.Single(x => !x.IsCrash);
        Assert.Equal(2, error.Count);

        var list = WebUtility.HtmlDecode(await client.GetStringAsync("/errors"));
        Assert.Contains("2× · ostatnio", list);
        Assert.Contains("aplikacja 1.10.0", list);

        var page = await client.GetStringAsync($"/errors/{error.Id}");
        Assert.Contains("Vulcanova.&lt;Load&gt;d__1.MoveNext()", page);
        Assert.DoesNotContain("<Load>", page);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MetricsToken);
        Assert.Contains("lantern_error_reports{kind=\"error\"} 2\n", await client.GetStringAsync("/metrics"));

        await PostAsync(client, $"/errors/{error.Id}", $"/errors/{error.Id}");
        Assert.True(Assert.Single(Errors.GetAll()).IsCrash);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/errors/{error.Id}")).StatusCode);
    }

    [Fact]
    public async Task UsersAreListedWithTheirErrors()
    {
        var (counted, uncounted, unknown) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Installs.Record(counted, "ios", "26", "1.0.0");
        using var client = await CreateSignedInClientAsync();

        foreach (var installId in new Guid?[] { counted, counted, uncounted, null })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await ReportErrorAsync(false, "Error", "at", "1.0.0", installId)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await ReportErrorAsync(false, "Error", "at", "1.0.0", Guid.Empty)).StatusCode);

        var error = Assert.Single(Errors.GetAll());
        Assert.Equal(4, error.Count);
        Assert.Equal([(counted, 2), (uncounted, 1)], error.Installs.Select(x => (x.InstallId, x.Count)));

        var users = await client.GetStringAsync("/users");
        Assert.Contains($"/users/{counted}", users);
        Assert.DoesNotContain($"/users/{uncounted}", users);

        var page = await client.GetStringAsync($"/errors/{error.Id}");
        Assert.Contains($"/users/{counted}", page);
        Assert.Contains($"/users/{uncounted}", page);

        Assert.Contains($"/errors/{error.Id}", await client.GetStringAsync($"/users/{counted}"));
        Assert.Contains($"/errors/{error.Id}", await client.GetStringAsync($"/users/{uncounted}"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/users/{unknown}")).StatusCode);
    }

    [Theory]
    [InlineData("", "abc")]
    [InlineData("q=+AAAA1111+", "a")]
    [InlineData("q=zolw+telefon", "a")]
    [InlineData("q=telefon+brak", "")]
    [InlineData("system=android-15", "b")]
    [InlineData("app=1.0.0", "ab")]
    [InlineData("backend=librus", "a")]
    [InlineData("backend=_none", "b")]
    [InlineData("backend=_unknown", "c")]
    [InlineData("errors=true", "b")]
    [InlineData("note=true", "a")]
    [InlineData("seen=week", "abc")]
    [InlineData("seen=inactive", "")]
    [InlineData("app=1.0.0&system=ios-26&q=&seen=", "a")]
    [InlineData("app=<x>&seen=x&errors=x&p=x", "")]
    public async Task UsersAreSearchedAndFiltered(string query, string expected)
    {
        var ids = new Dictionary<char, Guid>
        {
            ['a'] = Guid.Parse("aaaa1111-0000-4000-8000-000000000001"),
            ['b'] = Guid.Parse("bbbb2222-0000-4000-8000-000000000002"),
            ['c'] = Guid.Parse("cccc3333-0000-4000-8000-000000000003")
        };
        Installs.Record(ids['a'], "ios", "26", "1.0.0", ["librus", "usos"]);
        Installs.Record(ids['b'], "android", "15", "1.0.0", []);
        Installs.Record(ids['c'], "ios", "26", "1.1.0");
        Installs.SaveNote(ids['a'], "Telefon\nŻółw");
        await ReportErrorAsync(false, "Error", "at", "1.0.0", ids['b']);
        using var client = await CreateSignedInClientAsync();

        var page = await client.GetStringAsync($"/users?{query}");

        Assert.Equal(expected, string.Concat(ids.Where(x => page.Contains($"/users/{x.Value}")).Select(x => x.Key)));
        Assert.Equal(query != "", page.Contains($"Znaleziono {expected.Length} z 3."));
        Assert.DoesNotContain("<x>", page);
    }

    [Fact]
    public void ActivityFilterSeparatesRecentFromForgotten()
    {
        var now = DateTime.UtcNow;
        var seen = new[] { 0.5, 3, 20, 40 }.Select(days => new Install { LastSeenAt = now.AddDays(-days) }).ToArray();

        Assert.Equal([1, 2, 3, 1],
            new[] { InstallFilter.SeenDay, InstallFilter.SeenWeek, InstallFilter.SeenMonth, InstallFilter.NotSeenMonth }
                .Select(x => seen.Count(install => new InstallFilter { Seen = x }.Matches(install, null, false, now))));
    }

    [Fact]
    public async Task FilterIsKeptBetweenPages()
    {
        for (var i = 0; i <= UsersModel.PageSize; i++)
        {
            Installs.Record(Guid.NewGuid(), "ios", "26", "1.0.0");
            Installs.Record(Guid.NewGuid(), "ios", "26", "1.1.0");
        }

        using var client = await CreateSignedInClientAsync();
        var first = await client.GetStringAsync("/users?app=1.0.0&app=x&area=x&P=1&q=");
        var next = WebUtility.HtmlDecode(Regex.Match(first, "<a href=\"([^\"]+)\">Następna</a>").Groups[1].Value);

        Assert.Contains("Strona 1 z 2", first);
        Assert.Contains("app=1.0.0", next);
        Assert.Contains("<option selected=\"selected\" value=\"1.0.0\">", first);
        Assert.Single(Regex.Matches(await client.GetStringAsync(next), "/users/[0-9a-f-]{36}"));
        Assert.Contains("<option selected=\"selected\" value=\"9.9\">9.9 (0)", await client.GetStringAsync("/users?app=9.9&system=x&backend=x"));
    }

    [Fact]
    public async Task LongListOfUsersIsSplitIntoPages()
    {
        for (var i = 0; i <= UsersModel.PageSize; i++)
        {
            Installs.Record(Guid.NewGuid(), "ios", "26", "1.0.0");
        }

        using var client = await CreateSignedInClientAsync();
        var pages = new List<string[]>();

        foreach (var path in new[] { "/users", "/users?p=2", "/users?p=99", "/users?p=-1" })
        {
            pages.Add([.. Regex.Matches(await client.GetStringAsync(path), "/users/([0-9a-f-]{36})").Select(x => x.Groups[1].Value)]);
        }

        Assert.Equal([UsersModel.PageSize, 1, 1, UsersModel.PageSize], pages.Select(x => x.Length));
        Assert.Equal(UsersModel.PageSize + 1, pages[0].Union(pages[1]).Count());
    }

    [Fact]
    public void OnlyRecentInstallsOfAnErrorAreKept()
    {
        var ids = Enumerable.Range(0, ErrorStore.MaxInstalls + 1).Select(_ => Guid.NewGuid()).ToArray();

        foreach (var id in ids)
        {
            Errors.Record(false, "Error", "at", "ios", "26", "1.0", id);
        }

        var error = Assert.Single(Errors.GetAll());
        Assert.Equal(ids.Length, error.Count);
        Assert.Equal(ids[1..], error.Installs.Select(x => x.InstallId));
    }

    [Fact]
    public void OnlyRecentlySeenErrorsAreKept()
    {
        for (var i = 0; i <= ErrorStore.MaxGroups; i++)
        {
            Errors.Record(false, "Error", $"at {i}", "ios", "26", "1.0");
        }

        var details = Errors.GetAll().Select(x => x.Details).ToArray();
        Assert.Equal(ErrorStore.MaxGroups, details.Length);
        Assert.DoesNotContain("at 0", details);
        Assert.Contains($"at {ErrorStore.MaxGroups}", details);
    }

    [Theory]
    [InlineData("", "at", "1.0")]
    [InlineData("Error\n", "at", "1.0")]
    [InlineData("Error", null, "1.0")]
    [InlineData("Error", "", "1.0")]
    [InlineData(" ", "at", "1.0")]
    [InlineData("Error", " \n ", "1.0")]
    [InlineData("Error", "at\0", "1.0")]
    [InlineData("Error", "at", "1.0\"")]
    public async Task InvalidErrorIsRejected(string type, string? details, string appVersion)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await ReportErrorAsync(false, type, details, appVersion)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReportErrorAsync(false, "Error", new string('a', 8001), "1.0")).StatusCode);
        Assert.Empty(Errors.GetAll());
    }

    private Task<HttpResponseMessage> ReportErrorAsync(bool isCrash, string type, string? details, string appVersion,
        Guid? installId = null) =>
        CreateClient().PostAsJsonAsync("/api/errors", new { isCrash, type, details, platform = "ios", osVersion = "26", appVersion, installId });

    private InstallStore Installs => _app.Services.GetRequiredService<InstallStore>();

    private ErrorStore Errors => _app.Services.GetRequiredService<ErrorStore>();

    private NoticeStore Store => _app.Services.GetRequiredService<NoticeStore>();

    private AdminStore Admins => _app.Services.GetRequiredService<AdminStore>();

    private HttpClient CreateClient() => _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private void Save(string title, Action<Notice>? change = null)
    {
        var notice = new Notice { IsPublished = true, CreatedAt = DateTime.UtcNow, Title = title, Summary = title };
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
