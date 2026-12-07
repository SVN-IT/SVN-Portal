using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Toast.Tests;

/// <summary>Màn Mẫu tem: thêm / sửa / trùng / xoá / xem trước qua API, chạy trên SQLite tạm.</summary>
public class LabelTemplateTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    const string Zpl = "^XA^PW2362^LL3543^FO100,100^A0N,90,91^FD{P_NUMBER}^FS^FO100,300^A0N,90,91^FD{PO}^FS^XZ";

    [Fact]
    public async Task Create_update_duplicate_delete()
    {
        var (client, token) = await LoginAsync();
        var body = new { defaultCode = "PN-1", type = "Box", operation = "Toast", size = "4x6", dpi = 600, zplData = Zpl, variables = Array.Empty<object>() };

        var created = await PostAsync(client, token, "/admin/label-template/api", body);
        Assert.True(created.GetProperty("success").GetBoolean(), created.ToString());
        int id = created.GetProperty("id").GetInt32();

        var dup = await PostAsync(client, token, "/admin/label-template/api", body);
        Assert.False(dup.GetProperty("success").GetBoolean());
        Assert.Contains("đã tồn tại", dup.GetProperty("error").GetString());

        var updated = await PostAsync(client, token, $"/admin/label-template/api/{id}", body with { size = "4x4" });
        Assert.True(updated.GetProperty("success").GetBoolean(), updated.ToString());

        var one = await client.GetFromJsonAsync<JsonElement>($"/admin/label-template/api/{id}");
        Assert.Equal("4x4", one.GetProperty("data").GetProperty("size").GetString());
        Assert.Equal(Zpl, one.GetProperty("data").GetProperty("zplData").GetString());

        var list = await client.GetFromJsonAsync<JsonElement>("/admin/label-template/api");
        Assert.Contains(list.GetProperty("data").EnumerateArray(), r => r.GetProperty("id").GetInt32() == id);

        var deleted = await PostAsync(client, token, $"/admin/label-template/api/{id}/delete", new { });
        Assert.True(deleted.GetProperty("success").GetBoolean());
    }

    // File thiết kế ZebraDesigner: chỉ lưu trữ, tải về nguyên byte; danh sách / chi tiết chỉ có tên file, không có nội dung
    [Fact]
    public async Task Design_file_upload_download_remove()
    {
        var (client, token) = await LoginAsync();
        var created = await PostAsync(client, token, "/admin/label-template/api",
            new { defaultCode = "PN-DESIGN", type = "Box", operation = "Toast", size = "4x6", dpi = 300, zplData = Zpl, variables = Array.Empty<object>() });
        int id = created.GetProperty("id").GetInt32();
        byte[] bytes = [0x50, 0x4B, 0x03, 0x04, 0x00, 0xFF, 0x10, 0x20];

        async Task<JsonElement> Upload(string name, byte[] data)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(data), "file", name);
            using var req = new HttpRequestMessage(HttpMethod.Post, $"/admin/label-template/api/{id}/design") { Content = form };
            req.Headers.Add("RequestVerificationToken", token);
            var res = await client.SendAsync(req);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync<JsonElement>();
        }

        var wrong = await Upload("tem.prn", bytes);
        Assert.False(wrong.GetProperty("success").GetBoolean());

        var ok = await Upload("Tem POP SIGMA.nlbl", bytes);
        Assert.True(ok.GetProperty("success").GetBoolean(), ok.ToString());

        var list = await client.GetFromJsonAsync<JsonElement>("/admin/label-template/api");
        var row = list.GetProperty("data").EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == id);
        Assert.Equal("Tem POP SIGMA.nlbl", row.GetProperty("designFileName").GetString());
        var one = await client.GetFromJsonAsync<JsonElement>($"/admin/label-template/api/{id}");
        Assert.False(one.GetProperty("data").TryGetProperty("designFile", out _));

        var file = await client.GetAsync($"/admin/label-template/api/{id}/design");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(bytes, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal("Tem POP SIGMA.nlbl", file.Content.Headers.ContentDisposition?.FileNameStar ?? file.Content.Headers.ContentDisposition?.FileName?.Trim('"'));

        // Sửa mẫu không mất file
        var updated = await PostAsync(client, token, $"/admin/label-template/api/{id}",
            new { defaultCode = "PN-DESIGN", type = "Box", operation = "Toast", size = "4x4", dpi = 300, zplData = Zpl, variables = Array.Empty<object>() });
        Assert.True(updated.GetProperty("success").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/admin/label-template/api/{id}/design")).StatusCode);

        var removed = await PostAsync(client, token, $"/admin/label-template/api/{id}/design/delete", new { });
        Assert.True(removed.GetProperty("success").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/admin/label-template/api/{id}/design")).StatusCode);
    }

    [Fact]
    public async Task Invalid_size_is_rejected()
    {
        var (client, token) = await LoginAsync();
        var res = await PostAsync(client, token, "/admin/label-template/api",
            new { defaultCode = "PN-2", type = "Box", operation = "Toast", size = "9x9", dpi = 600, zplData = Zpl });
        Assert.Equal("Size không hợp lệ.", res.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Variables_follow_zpl_and_are_saved()
    {
        var (client, token) = await LoginAsync();
        // Gửi thừa biến OLD (không có trong ZPL), viết thường p_number, PO để trống
        var res = await PostAsync(client, token, "/admin/label-template/api", new
        {
            defaultCode = "PN-VAR", type = "Box", operation = "Toast", size = "4x6", dpi = 300, zplData = Zpl,
            variables = new[] { new { key = "OLD", value = "x" }, new { key = "p_number", value = " 7100406577 " }, new { key = "PO", value = "" } }
        });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());

        var one = await client.GetFromJsonAsync<JsonElement>($"/admin/label-template/api/{res.GetProperty("id").GetInt32()}");
        var data = one.GetProperty("data");
        Assert.Equal(300, data.GetProperty("dpi").GetInt32());
        var vars = data.GetProperty("variables").EnumerateArray().Select(v => (v.GetProperty("key").GetString(), v.GetProperty("value").GetString())).ToList();
        Assert.Equal([("P_NUMBER", "7100406577"), ("PO", "")], vars);
    }

    [Fact]
    public async Task Variable_value_with_zpl_control_char_is_rejected()
    {
        var (client, token) = await LoginAsync();
        var res = await PostAsync(client, token, "/admin/label-template/api", new
        {
            defaultCode = "PN-BAD", type = "Box", operation = "Toast", size = "4x6", dpi = 600, zplData = Zpl,
            variables = new[] { new { key = "PO", value = "12^34" } }
        });
        Assert.False(res.GetProperty("success").GetBoolean());
        Assert.Contains("{PO}", res.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Locked_template_cannot_be_updated_or_deleted_until_unlocked()
    {
        var (client, token) = await LoginAsync();
        var body = new { defaultCode = "PN-LOCK", type = "Box", operation = "Toast", size = "4x6", dpi = 600, zplData = Zpl };
        int id = (await PostAsync(client, token, "/admin/label-template/api", body)).GetProperty("id").GetInt32();

        Assert.True((await PostAsync(client, token, $"/admin/label-template/api/{id}/lock", new { locked = true })).GetProperty("success").GetBoolean());
        var update = await PostAsync(client, token, $"/admin/label-template/api/{id}", body with { size = "4x4" });
        Assert.False(update.GetProperty("success").GetBoolean());
        Assert.Contains("khoá", update.GetProperty("error").GetString());
        Assert.False((await PostAsync(client, token, $"/admin/label-template/api/{id}/delete", new { })).GetProperty("success").GetBoolean());

        Assert.True((await PostAsync(client, token, $"/admin/label-template/api/{id}/lock", new { locked = false })).GetProperty("success").GetBoolean());
        Assert.True((await PostAsync(client, token, $"/admin/label-template/api/{id}", body with { size = "4x4" })).GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Preview_renders_png()
    {
        var (client, token) = await LoginAsync();
        var res = await PostAsync(client, token, "/admin/label-template/api/preview", new { zplData = Zpl, size = "4x6", dpmm = 8, variables = new[] { new { key = "P_NUMBER", value = "7100406577" } } });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.Equal(1, res.GetProperty("totalLabels").GetInt32());
    }

    [Fact]
    public void Preview_uses_embedded_fonts()
    {
        var fonts = Toast.Web.Features.LabelTemplate.ZplPreviewService.DrawerOptions.FontManager;
        Assert.Equal("TeX Gyre Heros Cn", fonts.FontLoader("0").FamilyName);
        Assert.Equal("DejaVu Sans Mono", fonts.FontLoader("D").FamilyName);
    }

    [Fact]
    public async Task Api_without_login_returns_401()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        var res = await client.GetAsync("/admin/label-template/api");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    async Task<(HttpClient client, string token)> LoginAsync()
    {
        var result = await factory.LoginAsync();
        Assert.Contains("Danh sách mẫu tem", await result.client.GetStringAsync("/admin/label-template"));
        return result;
    }

    static Task<JsonElement> PostAsync(HttpClient client, string token, string url, object body) =>
        ToastFactory.PostAsync(client, token, url, body);
}
