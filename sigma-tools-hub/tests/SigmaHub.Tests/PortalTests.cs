using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SigmaHub.Web.Data;
using SigmaHub.Web.Features.Portal;
using SigmaHub.Web.Features.Viindoo;

namespace SigmaHub.Tests;

/// <summary>
/// Employee session end to end (ADR-002, ADR-005): /enter, /leave, /touch, 10 minute sliding, 12 hour cap, throttle (D18),
/// Viindoo down / slow (D2). Uses HubClock.Freeze, so it runs in the HubClock collection.
/// </summary>
[Collection(HubClockCollection.Name)]
public sealed class PortalTests : IClassFixture<HubFactory>, IDisposable
{
    readonly HubFactory factory;
    readonly ViindooStub stub = new ViindooStub()
        .Tag(1, "SVN 0902").Tag(2, "SVN0903")
        .Employee(10, "Nguyễn Văn An", [1], departmentId: 5, departmentName: "Sản xuất")
        .Employee(11, "Trần Bình", [2]);
    readonly WebApplicationFactory<Program> app;
    readonly IDisposable clock;
    DateTimeOffset now = DateTimeOffset.UtcNow;

    public PortalTests(HubFactory factory)
    {
        this.factory = factory;
        clock = HubClock.Freeze(() => now);
        app = stub.Use(factory);
    }

    public void Dispose()
    {
        app.Dispose();
        clock.Dispose();
    }

    HttpClient Client(WebApplicationFactory<Program>? on = null) =>
        (on ?? app).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, Dictionary<string, string>? form = null, bool xhr = false)
    {
        string token = HubFactory.Token(await client.GetStringAsync("/"));
        var fields = new Dictionary<string, string>(form ?? []) { ["__RequestVerificationToken"] = token };
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(fields) };
        if (xhr)
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return await client.SendAsync(req);
    }

    static Task<HttpResponseMessage> EnterAsync(HttpClient client, string digits) =>
        PostAsync(client, "/enter", new() { ["digits"] = digits });

    static async Task<bool> IsIdentifiedAsync(HttpClient client) => (await client.GetStringAsync("/")).Contains("id=\"pt-who\"");

    void ClearViindooCache() => ((MemoryCache)app.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);

    // ---- enter -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Anonymous_sees_code_form_and_no_viindoo_call()
    {
        string html = await Client().GetStringAsync("/");
        Assert.Contains("id=\"pt-enter\"", html);
        Assert.Contains(">SVN</span>", html);
        Assert.DoesNotContain("pt-who", html);
        Assert.Contains("data-idle-seconds=\"600\"", html);
        Assert.Empty(stub.Calls);
    }

    [Fact]
    public async Task Valid_code_identifies_employee_with_name_and_change_person_button()
    {
        var client = Client();
        var res = await EnterAsync(client, "0902");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/", res.Headers.Location?.OriginalString);

        string html = await client.GetStringAsync("/");
        Assert.Contains("Nguyễn Văn An", html);
        Assert.Contains("<small class=\"text-body-secondary\">SVN0902</small>", html);
        Assert.Contains(Res.Vi("Portal.ChangePerson"), html);
        // Greeting "Hello, <name> · <department>" (T-113)
        Assert.Matches("id=\"pt-greeting\"[\\s\\S]*?Nguyễn Văn An[\\s\\S]*?· Sản xuất", html);
        Assert.DoesNotContain("id=\"pt-enter\"", html);
        stub.AssertReadOnly();
    }

    [Fact]
    public async Task Session_cookie_is_persistent_http_only_and_separate_from_admin()
    {
        var res = await EnterAsync(Client(), "0902");
        string cookie = res.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("HubEmployee="));
        // Persistent: survives closing the browser (AC-14).
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(res.Headers.GetValues("Set-Cookie"), c => c.StartsWith("HubAdmin="));
    }

    [Fact]
    public async Task Unknown_code_shows_error_under_input_and_stays_anonymous()
    {
        var client = Client();
        await EnterAsync(client, "9999");
        string html = await client.GetStringAsync("/");
        Assert.Contains(Res.Vi(PortalController.NotFoundMessage), html);
        Assert.Contains("is-invalid", html);
        Assert.Contains("value=\"9999\"", html);
        Assert.DoesNotContain("pt-who", html);

        // The message is shown once (PRG + TempData)
        Assert.DoesNotContain(Res.Vi(PortalController.NotFoundMessage), await client.GetStringAsync("/"));
    }

    [Theory]
    [InlineData("12a4")]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("")]
    public async Task Bad_format_is_rejected_on_server_without_calling_viindoo(string digits)
    {
        var client = Client();
        await EnterAsync(client, digits);
        Assert.Contains(Res.Vi(PortalController.InvalidFormatMessage), await client.GetStringAsync("/"));
        Assert.Equal(0, stub.CallKwCount("hr.employee"));
    }

    [Fact]
    public async Task Viindoo_down_on_enter_shows_warning_and_does_not_identify()
    {
        stub.Failing = true;
        var client = Client();
        await EnterAsync(client, "0902");
        string html = await client.GetStringAsync("/");
        Assert.Contains(Res.Vi(PortalController.ViindooUnavailableMessage), html);
        Assert.DoesNotContain("pt-who", html);
    }

    [Fact]
    public async Task Failed_attempt_signs_out_previous_person()
    {
        // Shared machine: the next person typing a wrong code must not keep the previous identity.
        var client = Client();
        await EnterAsync(client, "0902");
        await EnterAsync(client, "9999");
        Assert.False(await IsIdentifiedAsync(client));
    }

    [Fact]
    public async Task Enter_without_antiforgery_token_is_rejected()
    {
        var res = await Client().PostAsync("/enter", new FormUrlEncodedContent(new Dictionary<string, string> { ["digits"] = "0902" }));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    // ---- leave / touch -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Change_person_clears_identification()
    {
        var client = Client();
        await EnterAsync(client, "0902");
        var res = await PostAsync(client, "/leave");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.False(await IsIdentifiedAsync(client));
    }

    [Fact]
    public async Task Idle_leave_over_xhr_returns_204_and_shows_notice()
    {
        var client = Client();
        await EnterAsync(client, "0902");
        var res = await PostAsync(client, "/leave?idle=true", xhr: true);
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        string html = await client.GetStringAsync("/");
        Assert.Contains(Res.Vi(PortalController.IdleMessage), html);
        Assert.DoesNotContain("pt-who", html);
    }

    [Fact]
    public async Task Touch_is_204_with_session_and_401_without()
    {
        var client = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "/touch", xhr: true)).StatusCode);
        await EnterAsync(client, "0902");
        var res = await PostAsync(client, "/touch", xhr: true);
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.Contains(res.Headers.GetValues("Set-Cookie"), c => c.StartsWith("HubEmployee="));
    }

    // ---- session lifetime (D1) -----------------------------------------------------------------------------------

    [Fact]
    public async Task Ten_minutes_without_request_ends_session()
    {
        var client = Client();
        await EnterAsync(client, "0902");
        now = now.AddMinutes(10).AddSeconds(1);
        Assert.False(await IsIdentifiedAsync(client));
        // AC-15: stays anonymous afterwards
        Assert.False(await IsIdentifiedAsync(client));
    }

    [Fact]
    public async Task Each_request_slides_the_ten_minutes()
    {
        var client = Client();
        await EnterAsync(client, "0902");
        for (int i = 0; i < 3; i++)
        {
            now = now.AddMinutes(9).AddSeconds(50);
            Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(client, "/touch", xhr: true)).StatusCode);
        }
        now = now.AddMinutes(9);
        Assert.True(await IsIdentifiedAsync(client));
    }

    [Fact]
    public async Task Twelve_hours_after_sign_in_ends_session_even_when_active()
    {
        var client = Client();
        var start = now;
        await EnterAsync(client, "0902");
        while (now < start.AddHours(12).AddMinutes(-9))
        {
            now = now.AddMinutes(9);
            Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(client, "/touch", xhr: true)).StatusCode);
        }
        now = start.AddHours(12).AddMinutes(-1);
        Assert.True(await IsIdentifiedAsync(client));
        now = start.AddHours(12).AddSeconds(1);
        Assert.False(await IsIdentifiedAsync(client));
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "/touch", xhr: true)).StatusCode);
    }

    // ---- Viindoo state on GET / ----------------------------------------------------------------------------------

    [Fact]
    public async Task Viindoo_down_after_sign_in_treats_as_anonymous_but_keeps_cookie()
    {
        var client = Client();
        await EnterAsync(client, "0902");
        stub.Failing = true;
        ClearViindooCache();

        string html = await client.GetStringAsync("/");
        Assert.Contains(Res.Vi(PortalController.ViindooUnavailableMessage), html);
        Assert.DoesNotContain("pt-who", html);

        stub.Failing = false;
        ClearViindooCache();
        Assert.True(await IsIdentifiedAsync(client));
    }

    [Fact]
    public async Task Code_no_longer_active_revokes_session()
    {
        var client = Client();
        await EnterAsync(client, "0903");
        stub.Employees.RemoveAll(e => e["id"]!.GetValue<int>() == 11);
        ClearViindooCache();

        string html = await client.GetStringAsync("/");
        Assert.Contains(Res.Vi(PortalController.RevokedMessage), html);
        Assert.DoesNotContain("pt-who", html);
        // Cookie is gone: next load is plain anonymous, no revoke notice again.
        Assert.DoesNotContain(Res.Vi(PortalController.RevokedMessage), await client.GetStringAsync("/"));
        await EnterAsync(client, "0903");
        Assert.Contains(Res.Vi(PortalController.NotFoundMessage), await client.GetStringAsync("/"));
    }

    [Fact]
    public async Task Slow_viindoo_does_not_hang_the_page()
    {
        // Same mechanism as production (HttpClient timeout, 10 s there), shortened so the test stays fast.
        using var slow = stub.Use(factory, b => b.ConfigureTestServices(s =>
            s.AddHttpClient(ViindooRpc.HttpClientName, c => c.Timeout = TimeSpan.FromMilliseconds(300))));
        var client = Client(slow);
        await EnterAsync(client, "0902");
        ((MemoryCache)slow.Services.GetRequiredService<IMemoryCache>()).Compact(1.0);
        stub.Delay = TimeSpan.FromSeconds(30);

        var watch = Stopwatch.StartNew();
        string html = await client.GetStringAsync("/");
        watch.Stop();
        Assert.Contains(Res.Vi(PortalController.ViindooUnavailableMessage), html);
        Assert.DoesNotContain("pt-who", html);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"GET / took {watch.Elapsed}");
    }

    [Fact]
    public async Task Echoed_digits_are_html_encoded()
    {
        var client = Client();
        await EnterAsync(client, "<b>");
        string html = await client.GetStringAsync("/");
        Assert.Contains("value=\"&lt;b&gt;\"", html);
        Assert.DoesNotContain("value=\"<b>\"", html);
    }

    [Fact]
    public void Viindoo_client_timeout_is_ten_seconds()
    {
        var http = factory.Services.GetRequiredService<IHttpClientFactory>().CreateClient(ViindooRpc.HttpClientName);
        Assert.Equal(TimeSpan.FromSeconds(10), http.Timeout);
    }

    // ---- throttle (D18, PM-6) ------------------------------------------------------------------------------------

    [Fact]
    public async Task Twenty_unknown_codes_lock_the_ip_for_two_minutes()
    {
        var client = Client();
        for (int i = 0; i < ThrottlePolicy.Enter.MaxFailures; i++)
        {
            // Rotating X-Forwarded-For must not help (PM-6).
            client.DefaultRequestHeaders.Remove("X-Forwarded-For");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.0.0.{i}");
            await EnterAsync(client, $"{9000 + i}");
        }
        await EnterAsync(client, "0902");
        string html = await client.GetStringAsync("/");
        Assert.Contains(Res.Vi(PortalController.ThrottledMessage), html);
        Assert.DoesNotContain("pt-who", html);

        now = now.AddMinutes(2).AddSeconds(1);
        await EnterAsync(client, "0902");
        Assert.True(await IsIdentifiedAsync(client));
    }

    [Fact]
    public async Task Valid_codes_are_not_counted()
    {
        var client = Client();
        for (int i = 0; i < ThrottlePolicy.Enter.MaxFailures + 5; i++)
            await EnterAsync(client, "0902");
        await EnterAsync(client, "0903");
        Assert.Contains("Trần Bình", await client.GetStringAsync("/"));
    }

    // ---- error endpoint (T-101 review finding 2) -----------------------------------------------------------------

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Error_endpoint_accepts_any_method(string method)
    {
        var res = await Client().SendAsync(new HttpRequestMessage(new HttpMethod(method), "/error"));
        Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
    }
}
