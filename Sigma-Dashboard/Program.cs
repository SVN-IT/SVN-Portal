using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Sigma_Dashboard.Services;
using Sigma_Dashboard.Services.Configurations;
using Sigma_Dashboard.Services.Helpers;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient();
builder.Services.AddHttpContextAccessor();

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.Name = ".SigmaDashboard.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = ".SigmaDashboard.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;

        options.Events.OnValidatePrincipal = async context =>
        {
            var session = context.HttpContext.Session;
            string? loginResult = session.GetString("LoginResult");
            string? accessToken = session.GetString("JwtData");
            string? userInfo = session.GetString("UserInfo");

            if (loginResult != "True" || string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(userInfo))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

builder.Services.AddAuthorization();

//Add Configuration
AppConfig appConfig = builder.Configuration.GetSection("AppConfig").Get<AppConfig>();
DBConfiguration dBConfiguration = builder.Configuration.GetSection("DBConfiguration").Get<DBConfiguration>();
dBConfiguration.ProductMode = appConfig.ProductMode;

builder.Services.AddSingleton(appConfig);
builder.Services.AddSingleton(dBConfiguration);

//Add Services
builder.Services.AddSingleton<AppSettingServices>();
builder.Services.AddSingleton<SectionTimeServices>();
builder.Services.AddSingleton<OperationRegistrationService>();
builder.Services.AddScoped<IPermissionService, PermissionService>();

//Add Helper
builder.Services.AddSingleton<HomeControllerHelper>();
builder.Services.AddSingleton<DailyTargetControllerHelper>();
builder.Services.AddSingleton<HourlyTargetControllerHelper>();
builder.Services.AddSingleton<ReportControllerHelper>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UsePathBase(appConfig.LocationPath);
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
