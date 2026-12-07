using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Tests;

/// <summary>
/// ADR-006: resource completeness (both languages, placeholders, every key used in code exists) and the culture choice
/// (cookie only, Vietnamese by default, POST /culture with whitelist, antiforgery and local redirects).
/// </summary>
public class LocalizationTests(HubFactory factory) : IClassFixture<HubFactory>
{
    static string WebRoot() => Path.GetFullPath(Path.Combine(Res.ResourcesDir(), "..", ".."));

    // ---- resources ---------------------------------------------------------------------------------------------

    [Fact]
    public void Both_languages_have_the_same_keys_and_no_empty_values()
    {
        Assert.Equal(Res.AllVi.Keys.Order(), Res.AllEn.Keys.Order());
        Assert.All(Res.AllVi, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), kv.Key));
        Assert.All(Res.AllEn, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), kv.Key));
    }

    [Fact]
    public void Placeholders_match_between_languages()
    {
        static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order());
        foreach (var (key, vi) in Res.AllVi)
            Assert.True(Holes(vi) == Holes(Res.AllEn[key]), $"{key}: '{vi}' vs '{Res.AllEn[key]}'");
    }

    [Fact]
    public void English_texts_are_not_left_in_vietnamese()
    {
        // Brand / format-only values may be identical; everything else must be translated.
        string[] same = ["Tools.Field.NameEn", "Tools.Field.GroupEn", "Menu.Admins"];
        var untranslated = Res.AllVi.Where(kv => kv.Value == Res.AllEn[kv.Key] && !same.Contains(kv.Key)
            && Regex.IsMatch(kv.Value, "[À-ỹđĐ]")).Select(kv => kv.Key).ToList();
        Assert.Empty(untranslated);
    }

    [Fact]
    public void Every_key_used_in_code_exists()
    {
        string[] patterns = [@"\bL\[""([A-Za-z0-9_.]+)""",
            @"\bl\[""([A-Za-z0-9_.]+)""",
            @"hubT\('([A-Za-z0-9_.]+)'",
            @"new\(""([A-Z][A-Za-z0-9_.]+)""",
            @"= ""((?:Portal|Account|Tools|Access|Common|Viindoo)\.[A-Za-z0-9_.]+)"";"];
        var files = Directory.GetFiles(WebRoot(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".cshtml") || f.EndsWith(".js"))
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}themes{Path.DirectorySeparatorChar}"));
        var missing = new List<string>();
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            foreach (string pattern in patterns)
                foreach (Match m in Regex.Matches(text, pattern))
                {
                    string key = m.Groups[1].Value;
                    // Comment examples, and dynamic prefixes checked below (Color.<key>, Lang.<culture>)
                    if (key is "Js.Key" or "Js.xxx" or "Color." or "Lang.")
                        continue;
                    if (!Res.AllVi.ContainsKey(key))
                        missing.Add($"{Path.GetFileName(file)}: {key}");
                }
        }
        Assert.Empty(missing);
        foreach (string color in ToolPalette.Colors)
            Assert.True(Res.AllVi.ContainsKey("Color." + color), color);
        Assert.True(Res.AllVi.ContainsKey("Lang.vi") && Res.AllVi.ContainsKey("Lang.en"));
    }

    // ---- culture choice ----------------------------------------------------------------------------------------

    HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<HttpResponseMessage> SwitchAsync(HttpClient client, string culture, string? returnUrl = "/")
    {
        string token = HubFactory.Token(await client.GetStringAsync("/"));
        var form = new Dictionary<string, string> { ["culture"] = culture, ["__RequestVerificationToken"] = token };
        if (returnUrl != null)
            form["returnUrl"] = returnUrl;
        return await client.PostAsync("/culture", new FormUrlEncodedContent(form));
    }

    [Fact]
    public async Task Default_is_vietnamese_even_for_english_browsers_and_query_strings()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/?culture=en&ui-culture=en");
        req.Headers.Add("Accept-Language", "en-US,en;q=0.9");
        string html = await (await Client().SendAsync(req)).Content.ReadAsStringAsync();
        Assert.Contains("<html lang=\"vi\"", html);
        Assert.Contains(Res.Vi("Portal.Heading"), html);
        Assert.Contains("aria-pressed=\"true\" title=\"" + Res.Vi("Lang.vi") + "\">VI<", html);
    }

    [Fact]
    public async Task Switching_to_english_sets_cookie_redirects_and_translates_portal_and_admin()
    {
        var client = Client();
        var res = await SwitchAsync(client, "en", "/admin/account/login?x=1");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/admin/account/login?x=1", res.Headers.Location?.OriginalString);
        string cookie = res.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(".AspNetCore.Culture="));
        Assert.Contains("c%3Den%7Cuic%3Den", cookie);
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);

        string portal = await client.GetStringAsync("/");
        Assert.Contains("<html lang=\"en\"", portal);
        Assert.Contains(Res.En("Portal.Heading"), portal);
        Assert.DoesNotContain(Res.Vi("Portal.Heading"), portal);

        string login = await client.GetStringAsync("/admin/account/login");
        Assert.Contains("<html lang=\"en\"", login);
        Assert.Contains(Res.En("Account.LoginTitle"), login);

        // Back to Vietnamese
        await SwitchAsync(client, "vi");
        Assert.Contains(Res.Vi("Portal.Heading"), await client.GetStringAsync("/"));
    }

    [Theory]
    [InlineData("https://evil.test/")]
    [InlineData("//evil.test/")]
    [InlineData("/\\evil.test/")]
    [InlineData(null)]
    public async Task Switch_only_redirects_to_local_urls(string? returnUrl)
    {
        var res = await SwitchAsync(Client(), "en", returnUrl);
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/", res.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en-US")]
    [InlineData("")]
    public async Task Unsupported_culture_is_refused_without_cookie(string culture)
    {
        var res = await SwitchAsync(Client(), culture);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False(res.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith(".AspNetCore.Culture=")));
    }

    [Fact]
    public async Task Switch_requires_antiforgery()
    {
        var res = await Client().PostAsync("/culture", new FormUrlEncodedContent(new Dictionary<string, string> { ["culture"] = "en" }));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Client_strings_are_rendered_for_the_current_language()
    {
        var client = Client();
        string vi = await client.GetStringAsync("/");
        var block = Regex.Match(vi, @"window\.HubI18n = (\{.*?\});</script>").Groups[1].Value;
        var dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(block)!;
        Assert.Equal(Res.AllVi.Keys.Where(k => k.StartsWith("Js.")).Order(), dict.Keys.Order());
        Assert.Equal(Res.Vi("Js.Portal.CodeFormat"), dict["Js.Portal.CodeFormat"]);
        Assert.DoesNotContain(dict.Keys, k => !k.StartsWith("Js."));

        await SwitchAsync(client, "en");
        string en = await client.GetStringAsync("/");
        var enDict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
            Regex.Match(en, @"window\.HubI18n = (\{.*?\});</script>").Groups[1].Value)!;
        Assert.Equal(Res.En("Js.Portal.CodeFormat"), enDict["Js.Portal.CodeFormat"]);
    }

    [Fact]
    public async Task Error_endpoint_message_follows_language()
    {
        var client = Client();
        Assert.Contains(Res.Vi("Error.System"), await (await client.PostAsync("/error", null)).Content.ReadAsStringAsync());
        await SwitchAsync(client, "en");
        Assert.Contains(Res.En("Error.System"), await (await client.PostAsync("/error", null)).Content.ReadAsStringAsync());
    }
}
