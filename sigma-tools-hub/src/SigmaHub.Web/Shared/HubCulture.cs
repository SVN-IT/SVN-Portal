using System.Globalization;
using Microsoft.AspNetCore.Localization;

namespace SigmaHub.Web.Shared;

/// <summary>
/// UI languages (D27, ADR-006): Vietnamese by default, English on request. The choice lives only in the culture cookie;
/// browser Accept-Language and query strings are ignored so everyone starts in Vietnamese.
/// </summary>
public static class HubCulture
{
    public const string Vietnamese = "vi";
    public const string English = "en";
    public static readonly IReadOnlyList<string> Supported = [Vietnamese, English];

    public static bool IsSupported(string? culture) => culture != null && Supported.Contains(culture);

    public static bool IsEnglish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == English;

    public static string Current => IsEnglish ? English : Vietnamese;

    public static void Configure(RequestLocalizationOptions o)
    {
        var cultures = Supported.Select(c => new CultureInfo(c)).ToList();
        o.DefaultRequestCulture = new RequestCulture(Vietnamese);
        o.SupportedCultures = cultures;
        o.SupportedUICultures = cultures;
        o.ApplyCurrentCultureToResponseHeaders = false;
        o.RequestCultureProviders = [new CookieRequestCultureProvider()];
    }
}
