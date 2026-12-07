using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using SigmaHub.Web;
using SigmaHub.Web.Shared;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Account;
using SigmaHub.Web.Features.Admins;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Features.Signage;
using SigmaHub.Web.Features.Viindoo;

var builder = WebApplication.CreateBuilder(args);

// Hub time follows Hub:TimeZone (default Asia/Ho_Chi_Minh), not the server's zone. A wrong zone id fails at startup.
HubClock.Use(builder.Configuration["Hub:TimeZone"]);

// Dev machines without SQL Server set ConnectionStrings:HubSqlite and get a local file whose tables are created at startup.
// The real server leaves that key empty and uses SQL Server; its tables are created by the scripts in db/scripts/.
string? sqlitePath = builder.Configuration.GetConnectionString("HubSqlite");
builder.Services.AddDbContext<HubDbContext>(o =>
{
    if (!string.IsNullOrEmpty(sqlitePath))
        o.UseSqlite(sqlitePath);
    else
        o.UseSqlServer(builder.Configuration.GetConnectionString("Hub"),
            sql => sql.MigrationsHistoryTable(HubDbContext.MigrationsHistoryTable, HubDbContext.Schema));
});

// Viindoo, read-only (D15). The handler keeps the session cookie and is never recycled, so the login survives.
// Missing Viindoo keys do not stop the app: directories just report "unavailable" (ADR-001).
builder.Services.Configure<ViindooRpcOptions>(builder.Configuration.GetSection(ViindooRpcOptions.Section));
builder.Services.AddHttpClient(ViindooRpc.HttpClientName, c => c.Timeout = ViindooRpc.RequestTimeout)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = true, CookieContainer = new System.Net.CookieContainer() })
    .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
builder.Services.AddSingleton<ViindooRpc>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<EmployeeDirectory>();
builder.Services.AddSingleton<DepartmentDirectory>();

// Data Protection keys (antiforgery tokens + auth cookies) are persisted outside the build folder with a fixed app name.
// Otherwise keys live in memory / per app folder, so a restart or a new deploy folder turns open forms into 400s and logs
// everyone out (same lesson as toast). Default on Windows: C:\ProgramData\SigmaHub\DataProtection-Keys protected by machine DPAPI;
// other OSes (dev): <content root>/keys (gitignored).
string keysDir = builder.Configuration["Hub:DataProtectionKeysDir"] is { Length: > 0 } configuredKeys
    ? (Path.IsPathRooted(configuredKeys) ? configuredKeys : Path.Combine(builder.Environment.ContentRootPath, configuredKeys))
    : OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SigmaHub", "DataProtection-Keys")
        : Path.Combine(builder.Environment.ContentRootPath, "keys");
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("SigmaHub")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(keysDir)));
if (OperatingSystem.IsWindows())
    dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);

// Two independent cookies: HubAdmin (default scheme, admin pages) and HubEmployee (main page). Session rules live with
// their owners: AdminAuth (ADR-004) and EmployeeAuth (ADR-005).
builder.Services.AddAuthentication(AdminAuth.Scheme)
    .AddCookie(AdminAuth.Scheme, AdminAuth.ConfigureCookie)
    .AddCookie(EmployeeAuth.Scheme, EmployeeAuth.ConfigureCookie);
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddScoped<EmployeeAuth>();
builder.Services.Configure<SuperAdminOptions>(builder.Configuration.GetSection(SuperAdminOptions.Section));
builder.Services.AddSingleton<IPasswordHasher<HubAdmin>, PasswordHasher<HubAdmin>>();
builder.Services.AddScoped<AdminAuth>();
// Signage (REQ-002): files on disk outside the site folder, pairing codes in memory.
builder.Services.Configure<SignageOptions>(builder.Configuration.GetSection(SignageOptions.Section));
builder.Services.AddSingleton<MediaStore>();
builder.Services.AddSingleton<ScreenPairing>();
builder.Services.AddSingleton<SignageSignal>();
builder.Services.AddSingleton<ScreenResets>();
// UI languages vi / en from one shared resx pair; culture comes only from the cookie (ADR-006).
builder.Services.AddLocalization(o => o.ResourcesPath = "Shared/Resources");
builder.Services.Configure<RequestLocalizationOptions>(HubCulture.Configure);
builder.Services.AddControllersWithViews();
// Render Vietnamese text as-is instead of &#x...; entities (HTML special characters are still encoded).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
// Feature folders: views sit next to their controller in Features/<Name>/, shared layouts and partials in Shared/.
builder.Services.Configure<RazorViewEngineOptions>(o =>
{
    o.ViewLocationFormats.Clear();
    o.ViewLocationFormats.Add("/Features/{1}/{0}.cshtml");
    o.ViewLocationFormats.Add("/Shared/{0}.cshtml");
});

var app = builder.Build();

if (!string.IsNullOrEmpty(sqlitePath))
{
    DevSqlite.EnsureSchema(app.Services, sqlitePath);
    // Sample tools for looking at the main page locally; SQLite only, never SQL Server.
    if (app.Configuration.GetValue<bool>(DevSeed.ConfigKey))
        DevSeed.Run(app.Services);
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/error");

app.UseStaticFiles();
app.UseRequestLocalization();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
// Any method: UseExceptionHandler re-executes with the original method, so POST errors must land here too.
app.Map("/error", (IStringLocalizer<SharedResource> l) => Results.Problem(l["Error.System"].Value));

app.Run();

/// <summary>Entry point marker for WebApplicationFactory in tests.</summary>
public partial class Program;
