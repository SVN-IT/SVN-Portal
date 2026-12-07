using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Toast.Tests;

/// <summary>Kiểm tra app khởi động được và các trang cơ bản phản hồi (không cần DB).</summary>
public class SmokeTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    [Fact]
    public async Task Login_page_renders()
    {
        var res = await factory.CreateClient().GetAsync("/admin/account/login");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Đăng nhập", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Root_redirects_to_station()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var res = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/toast", res.Headers.Location?.OriginalString);
    }

    // Đường cũ /toast/admin/... tự chuyển sang /admin/... (giữ phần sau, query, phương thức)
    [Theory]
    [InlineData("GET", "/toast/admin", "/admin")]
    [InlineData("GET", "/toast/admin/label-template?q=POP", "/admin/label-template?q=POP")]
    [InlineData("POST", "/Toast/Admin/print/api/print", "/admin/print/api/print")]
    public async Task Old_admin_path_redirects(string method, string from, string to)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var res = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), from));
        Assert.Equal(HttpStatusCode.TemporaryRedirect, res.StatusCode);
        Assert.Equal(to, res.Headers.Location?.OriginalString);
        // /toast (màn trạm) không bị chuyển
        Assert.NotEqual(HttpStatusCode.TemporaryRedirect, (await client.GetAsync("/toast")).StatusCode);
    }

    [Fact]
    public async Task Station_is_open_without_login()
    {
        var res = await factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }).GetAsync("/toast");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("Trạm quét", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Admin_requires_login_and_login_lands_on_admin_home()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var res = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/admin/account/login", res.Headers.Location?.PathAndQuery);

        var loginPage = await client.GetStringAsync("/admin/account/login");
        var login = await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userName"] = "admin", ["password"] = "test-pass", ["__RequestVerificationToken"] = ToastFactory.Token(loginPage)
        }));
        Assert.Equal("/admin", login.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Layout_css_links_are_resolved_and_served()
    {
        // ~/ chỉ được đổi thành đường dẫn thật khi _ViewImports (tag helper) áp dụng cho layout trong Shared/
        var client = factory.CreateClient();
        var html = await client.GetStringAsync("/admin/account/login");
        Assert.DoesNotContain("href=\"~/", html);
        var css = await client.GetAsync("/themes/vuexy/vendor/css/core.css");
        Assert.Equal(HttpStatusCode.OK, css.StatusCode);
    }
}
