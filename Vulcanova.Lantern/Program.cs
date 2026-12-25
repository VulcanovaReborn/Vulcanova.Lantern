using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using LiteDB;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Vulcanova.Lantern;
using Vulcanova.Lantern.Accounts;
using Vulcanova.Lantern.Errors;
using Vulcanova.Lantern.Installs;
using Vulcanova.Lantern.Notices;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<LanternOptions>(builder.Configuration.GetSection("Lantern"));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(services =>
    TimeZoneInfo.FindSystemTimeZoneById(services.GetRequiredService<IOptions<LanternOptions>>().Value.TimeZone));
builder.Services.AddSingleton(services =>
{
    var directory = Directory.CreateDirectory(services.GetRequiredService<IOptions<LanternOptions>>().Value.DataDirectory);

    return new LiteDatabase(new ConnectionString { Filename = Path.Combine(directory.FullName, "lantern.db") },
        new BsonMapper { EnumAsInteger = false }) { UtcDate = true };
});
builder.Services.AddSingleton<NoticeStore>();
builder.Services.AddSingleton<AdminStore>();
builder.Services.AddSingleton<InstallStore>();
builder.Services.AddSingleton<ErrorStore>();

builder.Services.AddDataProtection().SetApplicationName("Lantern");
builder.Services.AddOptions<Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions>()
    .Configure<IOptions<LanternOptions>, ILoggerFactory>((options, lantern, loggers) =>
        options.XmlRepository = new Microsoft.AspNetCore.DataProtection.Repositories.FileSystemXmlRepository(
            Directory.CreateDirectory(Path.Combine(lantern.Value.DataDirectory, "keys")), loggers));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "lantern";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.LoginPath = "/login";
    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.Events.OnValidatePrincipal = AdminSession.ValidateAsync;
});
builder.Services.AddAuthorization(options => options.FallbackPolicy = options.DefaultPolicy);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        int? limit = !HttpMethods.IsPost(context.Request.Method) ? null
            : context.Request.Path.StartsWithSegments("/login") ? 10
            : context.Request.Path.StartsWithSegments(InstallsApi.Path) ? 300
            : context.Request.Path.StartsWithSegments(ErrorsApi.Path) ? 200
            : null;

        return limit is { } permits
            ? RateLimitPartition.GetFixedWindowLimiter($"{permits} {GetNetwork(context.Connection.RemoteIpAddress)}",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(5) })
            : RateLimitPartition.GetNoLimiter("");
    });
});

builder.Services.AddRazorPages(options => options.Conventions.AllowAnonymousToPage("/Login"));
builder.Services.AddRouting(options => options.LowercaseUrls = true);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseStatusCodePages();
app.Use((context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "same-origin";

    return next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.Use((context, next) =>
{
    var isAllowed = context.GetAdmin() is not { MustChangePassword: true }
        || context.Request.Path.StartsWithSegments("/settings")
        || context.Request.Path.StartsWithSegments("/logout")
        || context.Request.Path.StartsWithSegments("/api")
        || context.Request.Path.StartsWithSegments("/metrics");

    if (isAllowed)
    {
        return next();
    }

    context.Response.Redirect("/settings");

    return Task.CompletedTask;
});

app.MapNoticesApi();
app.MapInstallsApi();
app.MapErrorsApi();
app.MapMetrics();
app.MapRazorPages();

PrepareAdmins(app.Services);

app.Run();

static string GetNetwork(IPAddress? address) => address switch
{
    null => "",
    { IsIPv4MappedToIPv6: true } => address.MapToIPv4().ToString(),
    { AddressFamily: AddressFamily.InterNetworkV6 } => Convert.ToHexString(address.GetAddressBytes(), 0, 8),
    _ => address.ToString()
};

static void PrepareAdmins(IServiceProvider services)
{
    var admins = services.GetRequiredService<AdminStore>();
    var logger = services.GetRequiredService<ILogger<AdminStore>>();

    if (admins.GetAll().Count == 0)
    {
        logger.LogWarning("Utworzono konto admin z jednorazowym hasłem: {Password}", admins.Create("admin"));
    }

    if (services.GetRequiredService<IOptions<LanternOptions>>().Value.ResetPasswordOf is { Length: > 0 } name
        && admins.FindByName(name) is { } admin)
    {
        logger.LogWarning("Nowe jednorazowe hasło konta {Name}: {Password}", admin.Name, admins.SetGeneratedPassword(admin));
    }
}

public partial class Program;
