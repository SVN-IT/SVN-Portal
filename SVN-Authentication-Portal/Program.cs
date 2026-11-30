using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Identity.Web;
using SVN_Authentication_Portal.Configurations;
using SVN_Authentication_Portal.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

var appConfig = builder.Configuration.GetSection("AppConfig").Get<AppConfig>() ?? new AppConfig();
var authenticationAPIConfig = builder.Configuration.GetSection("AuthenticationAPIConfig").Get<AuthenticationAPIConfig>() ?? new AuthenticationAPIConfig();
authenticationAPIConfig.ProductMode = appConfig.ProductMode;

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
})
.AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/Login";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.AddSingleton(appConfig);
builder.Services.AddSingleton(authenticationAPIConfig);
builder.Services.AddHttpContextAccessor();

builder.Services.AddHttpClient("AuthorizationApi", client =>
{
    var baseUrl = authenticationAPIConfig.GetBaseAPIURL();
    if (!string.IsNullOrWhiteSpace(baseUrl))
    {
        client.BaseAddress = new Uri(baseUrl);
    }
    client.Timeout = TimeSpan.FromSeconds(30);
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    ServerCertificateCustomValidationCallback = (message, cert, chain, errors) =>
    {
        if (cert != null && cert.Issuer.Contains("CN=localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        return errors == System.Net.Security.SslPolicyErrors.None;
    }
});

builder.Services.AddScoped<AuthorizationApiClient>();
builder.Services.AddScoped<SVNSignInManager>();
builder.Services.AddScoped<AccountService>();

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(8);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
