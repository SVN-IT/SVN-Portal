using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Toast.Web.Features.Pop;

namespace Toast.Tests;

/// <summary>
/// Màn POP (/pop): mẫu tem Công đoạn POP (giá trị sản phẩm lưu trong mẫu), WO không bắt buộc (WO "F8W974btPNK AP1" → mẫu "F8W974btPNK"),
/// người in nhập PO (chỉ số) + mã tuần WWYY, mỗi lần in 1 dòng log.
/// </summary>
public class PopTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    const string Zpl = "^XA^FD{P_NUMBER}|{DESC}|{CP_QTY}^FS^FDP.O.#{PO}^FS^FD{WEEK_CODE}HP^FS^FD{UNIT_UPC:UPC[12]}^FS^XZ";
    static readonly object Http = new { mode = "http", source = "manual", ip = "10.0.0.5", port = 9100 };

    // Viindoo giả: mọi WO là sản phẩm biến thể "<mã> AP1" như dữ liệu thật
    static WebApplicationFactory<Program> App(ToastFactory factory, int productId, string woCode) =>
        ViindooStub.Use(factory, (model, kwargs) => model == "mrp.production"
            ? "[" + ViindooStub.WoRow(ViindooStub.DomainValue(kwargs), productId, woCode, origin: "") + "]"
            : "[]", b =>
        {
            b.UseSetting("LabelTemplateOptions:Operations:0:Value", "Toast");
            b.UseSetting("LabelTemplateOptions:Operations:1:Value", "POP");
        });

    static async Task<(HttpClient client, string token, int templateId)> StartAsync(WebApplicationFactory<Program> app, string code)
    {
        var (admin, adminToken) = await ToastFactory.LoginAsync(app, "/admin/label-template");
        var template = await ToastFactory.PostAsync(admin, adminToken, "/admin/label-template/api", new
        {
            defaultCode = code, type = "Carton", operation = "POP", size = "4x4", dpi = 300, zplData = Zpl,
            variables = new[]
            {
                new { key = "P_NUMBER", value = code }, new { key = "DESC", value = "STRAP, PC, PINK" },
                new { key = "CP_QTY", value = "6" }, new { key = "UNIT_UPC", value = "74588378627" }
            }
        });
        Assert.True(template.GetProperty("success").GetBoolean(), template.ToString());
        var client = app.CreateClient();
        string token = ToastFactory.Token(await client.GetStringAsync("/pop"));
        var list = await client.GetFromJsonAsync<JsonElement>("/pop/api/templates");
        int id = list.GetProperty("templates").EnumerateArray().Single(t => t.GetProperty("defaultCode").GetString() == code).GetProperty("id").GetInt32();
        return (client, token, id);
    }

    static Dictionary<string, JsonElement> Vars(JsonElement res) =>
        res.GetProperty("variables").EnumerateArray().ToDictionary(v => v.GetProperty("key").GetString()!);

    static Dictionary<string, string> Values(string po = "136047", string week = "4826") => new()
    {
        ["P_NUMBER"] = "F8W974btPNK", ["DESC"] = "STRAP, PC, PINK", ["CP_QTY"] = "6", ["UNIT_UPC"] = "74588378627", ["PO"] = po, ["WEEK_CODE"] = week
    };

    static Task<JsonElement> Print(HttpClient c, string token, int templateId, Dictionary<string, string> values, string? wo = null) =>
        ToastFactory.PostAsync(c, token, "/pop/api/print", new { templateId, wo, values, copies = 2, printer = Http, employeeCode = "SVN0215" });

    [Theory]
    // = Excel WEEKNUM(ngày, 2): 1/1/2026 là thứ Năm → tuần 1 = 1–4/1, thứ Hai 5/1 sang tuần 2
    [InlineData(2026, 1, 1, "0126")]
    [InlineData(2026, 1, 4, "0126")]
    [InlineData(2026, 1, 5, "0226")]
    [InlineData(2026, 11, 29, "4826")]
    [InlineData(2026, 11, 30, "4926")]
    [InlineData(2026, 12, 31, "5326")]
    [InlineData(2024, 1, 1, "0124")]   // 1/1 là thứ Hai
    [InlineData(2024, 1, 8, "0224")]
    [InlineData(2040, 12, 31, "5440")] // năm nhuận bắt đầu Chủ nhật: tuần 54
    public void Week_code_matches_excel_weeknum_type_2(int y, int m, int d, string expected) =>
        Assert.Equal(expected, PopService.WeekCode(new DateTime(y, m, d)));

    [Fact]
    public async Task Opens_wo_variant_and_picks_base_template()
    {
        using var app = App(factory, 6101, "F8W974btPNK AP1");
        var (c, _, templateId) = await StartAsync(app, "F8W974btPNK");

        var res = await c.GetFromJsonAsync<JsonElement>("/pop/api/wo?wo=05891");

        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        var ctx = res.GetProperty("context");
        Assert.Equal(templateId, ctx.GetProperty("template").GetProperty("id").GetInt32());
        Assert.Empty(ctx.GetProperty("warnings").EnumerateArray());
        var v = Vars(ctx);
        Assert.Equal("template", v["DESC"].GetProperty("source").GetString());
        Assert.Equal("input", v["PO"].GetProperty("source").GetString());
        Assert.Equal("", v["PO"].GetProperty("value").GetString());
        Assert.Equal("input", v["WEEK_CODE"].GetProperty("source").GetString());
        // Cú pháp {UNIT_UPC:UPC[12]} vẫn là biến UNIT_UPC
        Assert.True(v.ContainsKey("UNIT_UPC"));
    }

    [Fact]
    public async Task Prints_without_wo_logs_po_and_week_and_reprints()
    {
        using var app = App(factory, 6102, "F8W974btBLU AP1");
        var (c, token, templateId) = await StartAsync(app, "F8W974btBLU");

        var ctx = await ToastFactory.PostAsync(c, token, "/pop/api/context", new { templateId, wo = (object?)null });
        Assert.True(ctx.GetProperty("success").GetBoolean(), ctx.ToString());

        var res = await Print(c, token, templateId, Values());
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        string zpl = res.GetProperty("printed").GetProperty("agent").GetProperty("zpl").GetString()!;
        Assert.Contains("|6^FS^FDP.O.#136047^FS^FD4826HP^FS^FD5^FS", zpl); // UPC 74588378627 → số kiểm tra 5 (Excel cột J 745883786275)

        var recent = (await c.GetFromJsonAsync<JsonElement>("/pop/api/recent?code=F8W974btBLU")).GetProperty("recent").EnumerateArray().Single();
        Assert.Equal("136047", recent.GetProperty("po").GetString());
        Assert.Equal("4826", recent.GetProperty("dateCode").GetString());
        Assert.Equal(6, recent.GetProperty("qty").GetInt32());
        Assert.Equal(2, recent.GetProperty("copies").GetInt32());
        Assert.Equal("Pending", recent.GetProperty("status").GetString());

        var result = await ToastFactory.PostAsync(c, token, $"/pop/api/log/{res.GetProperty("logId").GetInt32()}/result", new { ok = true });
        Assert.True(result.GetProperty("success").GetBoolean());

        var again = await ToastFactory.PostAsync(c, token, $"/pop/api/log/{recent.GetProperty("id").GetInt32()}/reprint", new { copies = 1, printer = Http, employeeCode = "SVN0215" });
        Assert.True(again.GetProperty("success").GetBoolean(), again.ToString());
        Assert.Contains("P.O.#136047", again.GetProperty("printed").GetProperty("agent").GetProperty("zpl").GetString());
    }

    // Màn /admin/pop: PO + mã SP (tem đã in thật, pcs), truy xuất, In lại ghi log (người in Admin), không tính vào sản lượng
    [Fact]
    public async Task Admin_lists_po_traces_and_reprints_with_log()
    {
        using var app = App(factory, 6115, "F8W974btADM AP1");
        var (c, token, templateId) = await StartAsync(app, "F8W974btADM");
        var ok = await Print(c, token, templateId, Values(po: "137001", week: "4926"));
        await ToastFactory.PostAsync(c, token, $"/pop/api/log/{ok.GetProperty("logId").GetInt32()}/result", new { ok = true });
        var bad = await Print(c, token, templateId, Values(po: "137001", week: "5026"));
        await ToastFactory.PostAsync(c, token, $"/pop/api/log/{bad.GetProperty("logId").GetInt32()}/result", new { ok = false, error = "agent tắt" });
        int okId = ok.GetProperty("logId").GetInt32();

        var (admin, adminToken) = await ToastFactory.LoginAsync(app, "/admin/pop");
        Assert.Contains("js/pop-admin/pop-admin.js", await admin.GetStringAsync("/admin/pop"));
        JsonElement Group(JsonElement list) => list.GetProperty("data").EnumerateArray().Single(g => g.GetProperty("defaultCode").GetString() == "F8W974btADM");
        var g = Group(await admin.GetFromJsonAsync<JsonElement>("/admin/pop/api"));
        Assert.Equal("137001", g.GetProperty("po").GetString());
        Assert.Equal(2, g.GetProperty("prints").GetInt32());
        Assert.Equal(2, g.GetProperty("labels").GetInt32());   // lần lỗi không tính
        Assert.Equal(12, g.GetProperty("pcs").GetInt32());     // 2 tem × CP QTY 6
        Assert.Equal(1, g.GetProperty("failed").GetInt32());
        Assert.Equal(["4926", "5026"], g.GetProperty("weeks").EnumerateArray().Select(w => w.GetString()).ToArray());

        var info = await admin.GetFromJsonAsync<JsonElement>($"/admin/pop/api/log/{okId}/reprint");
        Assert.True(info.GetProperty("success").GetBoolean(), info.ToString());
        Assert.True(info.GetProperty("preview").GetProperty("success").GetBoolean());
        Assert.Equal(2, info.GetProperty("copies").GetProperty("total").GetInt32());

        var rp = await ToastFactory.PostAsync(admin, adminToken, $"/admin/pop/api/log/{okId}/reprint", new { copies = 3, printer = Http });
        Assert.True(rp.GetProperty("success").GetBoolean(), rp.ToString());
        Assert.Contains("^PQ3", rp.GetProperty("printed").GetProperty("agent").GetProperty("zpl").GetString());
        // Chỉ báo kết quả được cho dòng in lại, không đụng lần in gốc
        Assert.False((await ToastFactory.PostAsync(admin, adminToken, "/admin/pop/api/log/result", new { ids = new[] { okId }, ok = false })).GetProperty("success").GetBoolean());
        int rpId = rp.GetProperty("logIds")[0].GetInt32();
        Assert.True((await ToastFactory.PostAsync(admin, adminToken, "/admin/pop/api/log/result", new { ids = new[] { rpId }, ok = true })).GetProperty("success").GetBoolean());

        info = await admin.GetFromJsonAsync<JsonElement>($"/admin/pop/api/log/{rpId}/reprint"); // id dòng in lại → dòng gốc
        Assert.Equal(okId, info.GetProperty("row").GetProperty("id").GetInt32());
        Assert.Equal(5, info.GetProperty("copies").GetProperty("total").GetInt32());
        var last = info.GetProperty("history").EnumerateArray().Last();
        Assert.Equal("Admin", last.GetProperty("employeeCode").GetString());
        Assert.Equal("Admin admin", last.GetProperty("employeeName").GetString());

        g = Group(await admin.GetFromJsonAsync<JsonElement>("/admin/pop/api"));
        Assert.Equal(2, g.GetProperty("labels").GetInt32());
        Assert.Equal(3, g.GetProperty("reprintLabels").GetInt32());

        var detail = await admin.GetFromJsonAsync<JsonElement>("/admin/pop/api/po?po=137001&code=F8W974btADM");
        Assert.Equal(2, detail.GetProperty("rows").GetArrayLength());
        var found = (await admin.GetFromJsonAsync<JsonElement>("/admin/pop/api/search?q=137001")).GetProperty("rows");
        Assert.Equal(2, found.GetArrayLength());
        Assert.Equal(5, found.EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == okId).GetProperty("copies").GetProperty("total").GetInt32());
        // Màn /pop "Đã in gần đây" không hiện dòng in lại của admin
        Assert.Equal(2, (await c.GetFromJsonAsync<JsonElement>("/pop/api/recent?code=F8W974btADM")).GetProperty("recent").GetArrayLength());
    }

    [Fact]
    public async Task Offline_templates_keep_only_input_variables_and_sync_logs_once()
    {
        using var app = App(factory, 6104, "F8W974btGRN AP1");
        var (c, token, templateId) = await StartAsync(app, "F8W974btGRN");

        var ping = await c.GetFromJsonAsync<JsonElement>("/pop/api/ping");
        Assert.True(ping.GetProperty("db").GetBoolean());

        // Mẫu lưu trên máy: đã điền giá trị trong mẫu (cả số kiểm tra UPC), còn {PO} / {WEEK_CODE}; có bản 300 và 600 dpi
        var offline = await c.GetFromJsonAsync<JsonElement>("/pop/api/offline");
        var t = offline.GetProperty("templates").EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == templateId);
        Assert.Equal(JsonValueKind.Null, t.GetProperty("error").ValueKind);
        string zpl = t.GetProperty("zplByDpi").GetProperty("300").GetString()!;
        Assert.Contains("^FDF8W974btGRN|STRAP, PC, PINK|6^FS^FDP.O.#{PO}^FS^FD{WEEK_CODE}HP^FS^FD5^FS", zpl);
        Assert.True(t.GetProperty("zplByDpi").TryGetProperty("600", out _));

        // Có kết nối lại: ghi log; gửi lại cùng lần in (mất trả lời) không ghi đôi
        var item = new
        {
            templateId, defaultCode = "F8W974btGRN", version = t.GetProperty("version").GetString(), wo = (string?)null,
            values = new Dictionary<string, string>(Values(po: "777")) { ["P_NUMBER"] = "F8W974btGRN" },
            copies = 3, employeeCode = "SVN0215", printedAt = "2026-12-02T09:15:30", printTarget = "ZT610 · 10.0.0.5:9100 · 600 dpi"
        };
        var first = await ToastFactory.PostAsync(c, token, "/pop/api/offline/sync", new { items = new[] { item } });
        Assert.Equal(1, first.GetProperty("added").GetInt32());
        var again = await ToastFactory.PostAsync(c, token, "/pop/api/offline/sync", new { items = new[] { item } });
        Assert.Equal(0, again.GetProperty("added").GetInt32());

        var recent = (await c.GetFromJsonAsync<JsonElement>("/pop/api/recent?code=F8W974btGRN")).GetProperty("recent").EnumerateArray().Single();
        Assert.Equal("777", recent.GetProperty("po").GetString());
        Assert.Equal(3, recent.GetProperty("copies").GetInt32());
        Assert.Equal("Printed", recent.GetProperty("status").GetString());
        Assert.StartsWith("In khi mất mạng (offline) · ZT610", recent.GetProperty("printTarget").GetString());
    }

    [Fact]
    public async Task Rejects_non_digit_po_bad_week_and_missing_values()
    {
        using var app = App(factory, 6103, "F8W974btWHT AP1");
        var (c, token, templateId) = await StartAsync(app, "F8W974btWHT");

        var letters = await Print(c, token, templateId, Values(po: "P.O.#136047"));
        Assert.Equal("PO", letters.GetProperty("field").GetString());
        var badWeek = await Print(c, token, templateId, Values(week: "5526"));
        Assert.Equal("WEEK_CODE", badWeek.GetProperty("field").GetString());
        var noPo = await Print(c, token, templateId, Values(po: ""));
        Assert.False(noPo.GetProperty("success").GetBoolean());
        Assert.Contains("{PO}", noPo.GetProperty("error").GetString());

        // Mẫu khác sản phẩm của WO: cảnh báo
        var other = await ToastFactory.PostAsync(c, token, "/pop/api/context",
            new { templateId, wo = new Dictionary<string, string> { ["name"] = "NM/MO/1", ["product_code"] = "F8W973btBLK AP1" } });
        Assert.Contains("F8W973btBLK AP1", other.GetProperty("warnings")[0].GetString());
    }
}
