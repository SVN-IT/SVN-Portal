using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.LabelVariables;

namespace Toast.Tests;

/// <summary>Biến tự điền (Configs/label-variables.json): file được nạp, biến Optional được để trống, biến theo dự án, màn Biến tem ghi file.</summary>
public class LabelVariableTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    static readonly LabelVariablesOptions Config = new()
    {
        Variables =
        [
            new() { Key = "NOTE", Source = "manual", Optional = true },
            new() { Key = "LOT", Source = "manual" }
        ]
    };

    [Fact]
    public void Optional_variable_may_be_blank_and_prints_empty()
    {
        const string zpl = "^XA^FD{LOT}|{NOTE}^FS^XZ";
        var optional = LabelVariableResolver.OptionalKeys(Config, null);

        Assert.Contains("{LOT}", LabelVariableResolver.Fill(zpl, new() { ["LOT"] = "", ["NOTE"] = "" }, out _, optional));
        Assert.Null(LabelVariableResolver.Fill(zpl, new() { ["LOT"] = "L1", ["NOTE"] = "" }, out string filled, optional));
        Assert.Equal("^XA^FDL1|^FS^XZ", filled);

        var template = new LabelTemplate { ZplData = zpl };
        Assert.Equal(["LOT"], LabelVariableResolver.MissingKeys(template, Config));
        Assert.True(LabelVariableResolver.Resolve(template, Config, new LabelContext()).Single(v => v.Key == "NOTE").Optional);
    }

    [Fact]
    public void Project_variable_wins_over_shared()
    {
        var config = new LabelVariablesOptions
        {
            Variables =
            [
                new() { Key = "P_NUMBER", Source = "wo", Field = "customer_part_number" },
                new() { Key = "P_NUMBER", Project = "Walter", Source = "wo", Field = "product_code", Optional = true },
                new() { Key = "NOTE", Project = "Walter", Source = "manual" }
            ]
        };
        var wo = new Dictionary<string, string> { ["customer_part_number"] = "750-11-001", ["product_code"] = "WHOH-750-11-001" };
        const string zpl = "^XA^FD{P_NUMBER}{NOTE}^FS^XZ";

        var walter = LabelVariableResolver.Resolve(new LabelTemplate { ZplData = zpl, Operation = "walter" }, config, new LabelContext(wo));
        Assert.Equal("WHOH-750-11-001", walter.Single(v => v.Key == "P_NUMBER").Value);
        Assert.Contains("P_NUMBER", LabelVariableResolver.OptionalKeys(config, "Walter"));

        var toast = new LabelTemplate { ZplData = zpl, Operation = "Toast" };
        Assert.Equal("750-11-001", LabelVariableResolver.Resolve(toast, config, new LabelContext(wo)).Single(v => v.Key == "P_NUMBER").Value);
        Assert.DoesNotContain("P_NUMBER", LabelVariableResolver.OptionalKeys(config, "Toast"));
        // NOTE chỉ khai báo cho Walter -> mẫu Toast coi như chưa có nguồn
        Assert.Equal(["NOTE"], LabelVariableResolver.MissingKeys(toast, config));
    }

    [Fact]
    public async Task Service_saves_validates_locks_and_backs_up()
    {
        string dir = Path.Combine(Path.GetTempPath(), "toast-vars-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "label-variables.json");
        await File.WriteAllTextAsync(file, """
            {
              // comment cũ
              "LabelVariables": { "Variables": [ {"Key": "PO", "Label": "PO", "Source": "wo", "Field": "po"} ] }
            }
            """);
        using var app = factory.WithWebHostBuilder(b => b
            .UseSetting("Toast:LabelVariablesFile", file)
            .UseSetting("LabelTemplateOptions:Operations:50:Value", "Walter"));
        var svc = app.Services.GetRequiredService<LabelVariableService>();

        // Thêm: Key tự viết hoa, dự án theo đúng tên trong danh sách
        Assert.Null(await svc.SaveAsync(null, new() { Key = "flex_pn", Label = "Flex PN", Project = "walter", Source = "wo", Field = "product_code" }));
        // Trùng (dự án, key) / sai tên / dự án lạ / thiếu trường / định dạng sai
        Assert.NotNull(await svc.SaveAsync(null, new() { Key = "FLEX_PN", Project = "Walter", Source = "wo", Field = "po" }));
        Assert.NotNull(await svc.SaveAsync(null, new() { Key = "FLEX-PN", Source = "manual" }));
        Assert.NotNull(await svc.SaveAsync(null, new() { Key = "X", Project = "Không có", Source = "manual" }));
        Assert.NotNull(await svc.SaveAsync(null, new() { Key = "X", Source = "wo", Field = "khong_co" }));
        // Cùng key nhưng dùng chung thì được
        Assert.Null(await svc.SaveAsync(null, new() { Key = "FLEX_PN", Source = "manual", Optional = true }));

        var list = svc.Read();
        Assert.Equal(3, list.Count);
        Assert.Equal("Walter", list[1].Project);
        Assert.Equal("FLEX_PN", list[1].Key);
        Assert.Null(list[2].Field);

        // Khoá: không sửa / xoá được, mở khoá thì được
        var flex = new VariableRef("Walter", "FLEX_PN");
        Assert.Null(await svc.SetLockedAsync(flex, true));
        Assert.NotNull(await svc.SaveAsync(flex, new() { Key = "FLEX_PN", Project = "Walter", Source = "wo", Field = "name" }));
        Assert.NotNull(await svc.DeleteAsync(flex));
        Assert.Null(await svc.SetLockedAsync(flex, false));
        Assert.Null(await svc.SaveAsync(flex, new() { Key = "FLEX_PN2", Project = "Walter", Source = "wo", Field = "name" }));
        Assert.Null(await svc.DeleteAsync(new VariableRef(null, "po")));

        list = svc.Read();
        Assert.Equal(["FLEX_PN2", "FLEX_PN"], list.Select(v => v.Key));
        Assert.True(Directory.GetFiles(dir, "label-variables.json.bak-*").Length >= 1);
        // File ghi lại vẫn đọc được bằng cấu hình .NET (có comment đầu file)
        var reread = new ConfigurationBuilder().AddJsonFile(file).Build().GetSection(LabelVariablesOptions.Section).Get<LabelVariablesOptions>()!;
        Assert.Equal("Walter", reread.Variables[0].Project);
    }

    [Fact]
    public async Task Page_api_lists_saves_and_locks()
    {
        string dir = Path.Combine(Path.GetTempPath(), "toast-vars-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "label-variables.json");
        await File.WriteAllTextAsync(file, """{ "LabelVariables": { "Variables": [ {"Key": "PO", "Source": "wo", "Field": "po"} ] } }""");
        using var app = factory.WithWebHostBuilder(b => b.UseSetting("Toast:LabelVariablesFile", file));
        var c = app.CreateClient();
        var loginPage = await c.GetStringAsync("/admin/account/login");
        await c.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userName"] = "admin", ["password"] = "test-pass", ["__RequestVerificationToken"] = ToastFactory.Token(loginPage)
        }));
        string token = ToastFactory.Token(await c.GetStringAsync("/admin/label-variable"));

        var list = await c.GetFromJsonAsync<JsonElement>("/admin/label-variable/api");
        Assert.Equal("PO", list.GetProperty("data")[0].GetProperty("key").GetString());
        Assert.Contains(list.GetProperty("sources").EnumerateArray(), s => s.GetProperty("key").GetString() == "wo");

        var saved = await ToastFactory.PostAsync(c, token, "/admin/label-variable/api/save", new
        {
            original = new { project = (string?)null, key = "PO" },
            variable = new { key = "po", label = "PO đơn bán", source = "wo", field = "po", optional = true }
        });
        Assert.True(saved.GetProperty("success").GetBoolean(), saved.ToString());
        var locked = await ToastFactory.PostAsync(c, token, "/admin/label-variable/api/lock", new { project = (string?)null, key = "PO", locked = true });
        Assert.True(locked.GetProperty("success").GetBoolean());
        var deleted = await ToastFactory.PostAsync(c, token, "/admin/label-variable/api/delete", new { project = (string?)null, key = "PO" });
        Assert.False(deleted.GetProperty("success").GetBoolean());

        list = await c.GetFromJsonAsync<JsonElement>("/admin/label-variable/api");
        var po = list.GetProperty("data")[0];
        Assert.Equal("PO đơn bán", po.GetProperty("label").GetString());
        Assert.True(po.GetProperty("optional").GetBoolean());
        Assert.True(po.GetProperty("locked").GetBoolean());
    }

    [Fact]
    public async Task Test_by_wo_resolves_project_then_shared_and_lists_unused()
    {
        string dir = Path.Combine(Path.GetTempPath(), "toast-vars-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "label-variables.json");
        await File.WriteAllTextAsync(file, """
            { "LabelVariables": { "Variables": [
              {"Key": "CODE", "Source": "wo", "Field": "product_code"},
              {"Key": "CODE", "Project": "Toast", "Source": "wo", "Field": "name"},
              {"Key": "MODEL", "Source": "manual"},
              {"Key": "QTY", "Source": "package", "Field": "qty"},
              {"Key": "UNUSED", "Source": "wo", "Field": "product_qty"}
            ] } }
            """);
        using var stub = ViindooStub.Use(factory, (model, kwargs) => model == "mrp.production"
            ? "[" + ViindooStub.WoRow(ViindooStub.DomainValue(kwargs), 4201, "LT-4201") + "]" : "[]");
        using var app = stub.WithWebHostBuilder(b => b.UseSetting("Toast:LabelVariablesFile", file));
        var c = app.CreateClient();
        var loginPage = await c.GetStringAsync("/admin/account/login");
        await c.PostAsync("/admin/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userName"] = "admin", ["password"] = "test-pass", ["__RequestVerificationToken"] = ToastFactory.Token(loginPage)
        }));
        string token = ToastFactory.Token(await c.GetStringAsync("/admin/product"));
        var product = await ToastFactory.PostAsync(c, token, "/admin/product/api",
            new { productId = 4201, defaultCode = "LT-4201", name = "SP", barcode = "BC", pcsPerBox = 25 });
        Assert.True(product.GetProperty("success").GetBoolean(), product.ToString());
        var template = await ToastFactory.PostAsync(c, token, "/admin/label-template/api", new
        {
            defaultCode = "LT-4201", type = "Box", operation = "Toast", size = "4x6", dpi = 300,
            zplData = "^XA^FD{CODE}|{MODEL}|{QTY}|{NOPE}^FS^XZ", variables = new[] { new { key = "MODEL", value = "TGP300" } }
        });
        Assert.True(template.GetProperty("success").GetBoolean(), template.ToString());

        var res = await c.GetFromJsonAsync<JsonElement>("/admin/label-variable/api/test?wo=LT4201");
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.Equal("Toast", res.GetProperty("project").GetString());
        var rows = res.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("key").GetString()!);
        Assert.Equal("project", rows["CODE"].GetProperty("scope").GetString());
        Assert.Equal("NM/MO/LT4201", rows["CODE"].GetProperty("value").GetString());
        Assert.Equal("template", rows["MODEL"].GetProperty("scope").GetString());
        Assert.Equal("TGP300", rows["MODEL"].GetProperty("value").GetString());
        Assert.Equal("25", rows["QTY"].GetProperty("value").GetString()); // box giả đủ pcs / box
        Assert.Equal("none", rows["NOPE"].GetProperty("scope").GetString());
        Assert.True(rows["NOPE"].GetProperty("missing").GetBoolean());
        Assert.False(rows["UNUSED"].GetProperty("used").GetBoolean());

        // Không dùng mẫu, dự án dùng chung: mọi biến đã khai báo, CODE lấy biến dùng chung
        res = await c.GetFromJsonAsync<JsonElement>("/admin/label-variable/api/test?wo=LT4201&templateId=0");
        rows = res.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("key").GetString()!);
        Assert.Equal("shared", rows["CODE"].GetProperty("scope").GetString());
        Assert.Equal("LT-4201", rows["CODE"].GetProperty("value").GetString());
        Assert.True(rows["MODEL"].GetProperty("missing").GetBoolean());
        Assert.True(rows["UNUSED"].GetProperty("used").GetBoolean());
    }

    [Fact]
    public void Config_file_is_loaded()
    {
        var config = factory.Services.GetRequiredService<IOptionsMonitor<LabelVariablesOptions>>().CurrentValue;
        Assert.Contains(config.Variables, v => v.Key == "QTY");
    }
}
