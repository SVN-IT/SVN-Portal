using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Toast.Tests;

/// <summary>Màn Cài đặt: ghi thẳng file appsettings (test dùng file tạm qua Toast:SettingsFile).</summary>
public class SettingsTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    const string Initial = """
        {
          // comment bị mất khi ghi (người dùng chấp nhận)
          "ConnectionStrings": { "Toast": "Server=x;Password=secret" },
          "Toast": {
            "AdminUsers": [ { "UserName": "admin", "Password": "test-pass" }, { "UserName": "lead", "Password": "old" } ],
            "LeaderPin": 4321,
            "PushProduction": true,
            "AutoEndInactiveHours": 4,
            "ClientLogDir": "C:\\logs",
            "TestWo": { "Name": "NM/MO/991144", "ProductId": 9999, "ProductQty": 1000, "Cases": "giữ" }
          },
          "LabelTemplateOptions": { "Types": [ { "Value": "Box" } ], "Operations": [ { "Value": "Toast", "IsDefault": true } ], "Sizes": [ { "Value": "4x6", "Description": "101.6 × 152.4 mm" } ] },
          "ViindooProjects": { "Projects": [ { "Name": "Toast", "Customer": "Toast, Inc.", "SubTypes": [ "Dock" ] } ] },
          "Viindoo": { "Url": "https://viindoo.test", "Password": "v-secret" },
        }
        """;

    async Task<(HttpClient client, string token, string file, WebApplicationFactory<Program> app)> StartAsync()
    {
        string dir = Path.Combine(Path.GetTempPath(), "toast-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "appsettings.json");
        await File.WriteAllTextAsync(file, Initial);
        var app = factory.WithWebHostBuilder(b => b.UseSetting("Toast:SettingsFile", file));
        var client = app.CreateClient();
        var loginPage = await client.GetStringAsync("/admin/account/login");
        await client.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userName"] = "admin", ["password"] = "test-pass", ["__RequestVerificationToken"] = ToastFactory.Token(loginPage)
        }));
        return (client, ToastFactory.Token(await client.GetStringAsync("/admin/settings")), file, app);
    }

    [Fact]
    public async Task Save_writes_only_page_keys_and_keeps_secrets()
    {
        var (c, token, file, app) = await StartAsync();
        using var _ = app;
        var got = await c.GetFromJsonAsync<JsonElement>("/admin/settings/api");
        var data = got.GetProperty("data");
        Assert.Equal("Auto", data.GetProperty("station").GetProperty("pushProduction").GetString()); // true cũ = Auto
        Assert.True(data.GetProperty("station").GetProperty("hasLeaderPin").GetBoolean());
        Assert.DoesNotContain("4321", got.ToString());
        Assert.DoesNotContain("test-pass", got.ToString());
        // PIN của test đặt bằng UseSetting (đứng sau file) -> báo bị đè, không lộ giá trị
        var pinOverride = got.GetProperty("overrides").GetProperty("Toast:LeaderPin").GetString();
        Assert.DoesNotContain("1234", pinOverride);

        var saved = await ToastFactory.PostAsync(c, token, "/admin/settings/api", new
        {
            station = new { pushProduction = "Manual", writeDashboardLog = true, requireLeaderPin = true, leaderPin = "", scanSyncEvery = 3, scanSyncIdleSeconds = 20,
                shifts = new object[]
                {
                    new { name = " Ngày ", start = "8h", end = "18:00", closeAt = "24:00" },
                    new { name = "Đêm", start = "20:00", end = "08:00", closeAt = (string?)null }
                } },
            adminUsers = new object[]
            {
                new { userName = "admin", originalUserName = "admin", password = "" },          // giữ mật khẩu
                new { userName = "leader", originalUserName = "lead", password = "" },          // đổi tên, giữ mật khẩu
                new { userName = "new", originalUserName = (string?)null, password = "p@ss" }
            },
            labelTemplate = new
            {
                types = new[] { new { value = "Box", description = (string?)null, isDefault = false }, new { value = "Plate", description = (string?)null, isDefault = false } },
                operations = new[] { new { value = "Toast", description = (string?)null, isDefault = true } },
                sizes = new[] { new { value = "4x4", description = "101.6 × 101.6 mm", isDefault = false } }
            },
            projects = new[] { new { name = "Toast", customer = "Toast, Inc.", note = "Trio", subTypes = new[] { "Dock", " Case ", "" } } },
            testWo = new { name = "NM/MO/991144", productId = 9999, productQty = 500, lotId = "PVT", po = "" }
        });
        Assert.True(saved.GetProperty("success").GetBoolean(), saved.ToString());
        Assert.Contains("Toast:AdminUsers", saved.GetProperty("changed").EnumerateArray().Select(x => x.GetString()));

        var root = JsonNode.Parse(await File.ReadAllTextAsync(file))!;
        Assert.Equal("Server=x;Password=secret", root["ConnectionStrings"]!["Toast"]!.GetValue<string>());
        Assert.Equal("v-secret", root["Viindoo"]!["Password"]!.GetValue<string>());
        Assert.Equal("C:\\logs", root["Toast"]!["ClientLogDir"]!.GetValue<string>());
        Assert.Equal("4321", root["Toast"]!["LeaderPin"]!.GetValue<string>());
        Assert.Equal("Manual", root["Toast"]!["PushProduction"]!.GetValue<string>());
        Assert.Null(root["Toast"]!["AutoEndInactiveHours"]); // bỏ hẳn tự kết thúc theo giờ không hoạt động
        // Ca chuẩn hoá HH:mm, giờ chốt trống thì không ghi
        Assert.Equal("""[{"Name":"Ngày","Start":"08:00","End":"18:00","CloseAt":"00:00"},{"Name":"Đêm","Start":"20:00","End":"08:00"}]""",
            root["Toast"]!["Shifts"]!.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Assert.Equal(["admin:test-pass", "leader:old", "new:p@ss"],
            root["Toast"]!["AdminUsers"]!.AsArray().Select(u => u!["UserName"] + ":" + u["Password"]));
        Assert.Equal("giữ", root["Toast"]!["TestWo"]!["Cases"]!.GetValue<string>()); // khoá khác trong TestWo giữ nguyên
        Assert.Equal(500, root["Toast"]!["TestWo"]!["ProductQty"]!.GetValue<int>());
        Assert.Equal(["Box", "Plate"], root["LabelTemplateOptions"]!["Types"]!.AsArray().Select(t => t!["Value"]!.GetValue<string>()));
        Assert.Equal(["Dock", "Case"], root["ViindooProjects"]!["Projects"]![0]!["SubTypes"]!.AsArray().Select(t => t!.GetValue<string>()));
        Assert.Contains("101.6 × 101.6 mm", await File.ReadAllTextAsync(file)); // chữ không bị mã hoá \u
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file)!, "appsettings.json.bak-*"));

        // Lưu lại y nguyên: không đổi gì, không sao lưu thêm
        var again = await ToastFactory.PostAsync(c, token, "/admin/settings/api", JsonSerializer.Deserialize<JsonElement>(saved.GetProperty("data").GetRawText()));
        Assert.True(again.GetProperty("success").GetBoolean(), again.ToString());
        Assert.Empty(again.GetProperty("changed").EnumerateArray());
        Directory.Delete(Path.GetDirectoryName(file)!, true);
    }

    [Fact]
    public async Task Save_rejects_locking_out_and_bad_values()
    {
        var (c, token, file, app) = await StartAsync();
        using var _ = app;
        string before = await File.ReadAllTextAsync(file);
        object Body(object[] users, bool requirePin = true, string pin = "", object[]? shifts = null) => new
        {
            station = new { pushProduction = "Off", requireLeaderPin = requirePin, leaderPin = pin, scanSyncIdleSeconds = 30, shifts = shifts ?? [] },
            adminUsers = users,
            labelTemplate = new
            {
                types = new[] { new { value = "Box" } }, operations = new[] { new { value = "Toast" } }, sizes = new[] { new { value = "4x6" } }
            },
            projects = Array.Empty<object>(),
            testWo = new { name = "" }
        };
        // xoá tài khoản đang đăng nhập
        var r1 = await ToastFactory.PostAsync(c, token, "/admin/settings/api", Body([new { userName = "lead", originalUserName = "lead" }]));
        Assert.Contains("đang đăng nhập", r1.GetProperty("error").GetString());
        // tài khoản mới không có mật khẩu
        var r2 = await ToastFactory.PostAsync(c, token, "/admin/settings/api",
            Body([new { userName = "admin", originalUserName = "admin" }, new { userName = "x", originalUserName = (string?)null }]));
        Assert.Contains("chưa có mật khẩu", r2.GetProperty("error").GetString());
        // trùng tên
        var r3 = await ToastFactory.PostAsync(c, token, "/admin/settings/api",
            Body([new { userName = "admin", originalUserName = "admin" }, new { userName = "ADMIN", originalUserName = "lead" }]));
        Assert.Contains("bị trùng", r3.GetProperty("error").GetString());
        // ca chốt trong giờ làm
        var r4 = await ToastFactory.PostAsync(c, token, "/admin/settings/api",
            Body([new { userName = "admin", originalUserName = "admin" }], shifts: [new { name = "Ngày", start = "08:00", end = "18:00", closeAt = "12:00" }]));
        Assert.Contains("Ca làm việc: Ca Ngày: giờ chốt 12:00 nằm trong giờ làm", r4.GetProperty("error").GetString());
        Assert.Equal(before, await File.ReadAllTextAsync(file)); // lỗi thì không ghi
        Directory.Delete(Path.GetDirectoryName(file)!, true);
    }

    // Màn Cài đặt hỏi server kiểm tra ca lúc đang sửa: lỗi / cảnh báo / giải thích từng ca, không ghi file
    [Fact]
    public async Task Shift_check_api_returns_errors_warnings_and_explanations()
    {
        var (c, token, file, app) = await StartAsync();
        using var _ = app;
        string before = await File.ReadAllTextAsync(file);
        var res = await ToastFactory.PostAsync(c, token, "/admin/settings/api/shifts", new object[]
        {
            new { name = "Ngày", start = "08:00", end = "21:00", closeAt = "00:00" },
            new { name = "Đêm", start = "20:00", end = "08:00", closeAt = "06:00" }
        });
        var check = res.GetProperty("check");
        Assert.Contains("Tự chốt 00:00 hôm sau", check.GetProperty("explain")[0].GetString());
        Assert.Contains(check.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("chồng 1 giờ"));
        Assert.Contains(check.GetProperty("errors").EnumerateArray(), e => e.GetString()!.Contains("Ca Đêm: giờ chốt 06:00 nằm trong giờ làm"));
        Assert.Equal(before, await File.ReadAllTextAsync(file));
        Directory.Delete(Path.GetDirectoryName(file)!, true);
    }
}
