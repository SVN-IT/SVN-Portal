using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Toast.Web.Data;
using Toast.Web.Features.WalterInbox;

namespace Toast.Tests;

/// <summary>
/// Màn Walter Inbox (/walter-inbox): WO → mẫu tem carton theo mã sản phẩm (Công đoạn Walter Inbox), Flex PN / Manufacture PN / QTY lấy từ Viindoo.
/// ID duy nhất theo ngày (04/12/2026, người dùng chốt): Carton ID C-{D/C}-{4 số}, Pallet ID P-{D/C thùng đầu}-{4 số}, sang D/C mới đếm lại; mỗi PO + mã SP
/// 1 pallet đang mở, đủ số thùng / pallet thì sang pallet mới; nhập số pcs thì tự chia thùng lẻ; ID in lỗi / huỷ bỏ, không cấp lại; Lot Code = mã tuần WWYY của D/C (giống POP), không nhập tay.
/// Mỗi test dùng D/C riêng (các test trong lớp dùng chung 1 DB, bộ đếm theo D/C).
/// </summary>
public class WalterInboxTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    const string Zpl = "^XA^FD{P_NUMBER}|{MFG_PN}|{PO}|{DC}|{QTY}|{CARTON_ID}|{PALLET_ID}|{REV}|{LOT_ID}|{VD_NAME}^FS^FDMA,{QR}^FS^XZ";
    // In qua HTTP trực tiếp: server chỉ trả việc in cho trình duyệt (không mở TCP trong test)
    static readonly object Http = new { mode = "http", source = "manual", ip = "10.0.0.5", port = 9100 };

    // Viindoo giả: mọi WO là sản phẩm productId với mã code, x_custcode có xuống dòng thừa như dữ liệu thật
    static Func<string, JsonElement, string> Responder(int productId, string code) => (model, kwargs) => model switch
    {
        "mrp.production" => "[" + ViindooStub.WoRow(ViindooStub.DomainValue(kwargs), productId, code, origin: "") + "]",
        "product.product" => """[{"id":""" + productId + ""","default_code":""" + JsonSerializer.Serialize(code) + ""","name":"Band","x_custcode":"750-11-001-015-03-500\n\n","x_quantity_per_code":2000}]""",
        _ => "[]"
    };

    async Task<(HttpClient client, string token, int templateId)> StartAsync(WebApplicationFactory<Program> app, string code)
    {
        var (admin, adminToken) = await ToastFactory.LoginAsync(app, "/admin/label-template");
        var template = await ToastFactory.PostAsync(admin, adminToken, "/admin/label-template/api", new
        {
            defaultCode = code, type = "Carton", operation = "Walter Inbox", size = "4x6", dpi = 300, zplData = Zpl,
            variables = new[] { new { key = "REV", value = "H" }, new { key = "VD_NAME", value = "Sigma Worldwide LLC" } }
        });
        Assert.True(template.GetProperty("success").GetBoolean(), template.ToString());
        var client = app.CreateClient();
        string token = ToastFactory.Token(await client.GetStringAsync("/walter-inbox"));
        var list = await client.GetFromJsonAsync<JsonElement>("/walter-inbox/api/templates");
        int id = list.GetProperty("templates").EnumerateArray().Single(t => t.GetProperty("defaultCode").GetString() == code).GetProperty("id").GetInt32();
        return (client, token, id);
    }

    static WebApplicationFactory<Program> App(ToastFactory factory, int productId, string code) =>
        ViindooStub.Use(factory, Responder(productId, code), b =>
        {
            b.UseSetting("LabelTemplateOptions:Operations:0:Value", "Toast");
            b.UseSetting("LabelTemplateOptions:Operations:1:Value", "Walter Inbox");
        });

    static Dictionary<string, JsonElement> Vars(JsonElement res) =>
        res.GetProperty("variables").EnumerateArray().ToDictionary(v => v.GetProperty("key").GetString()!);

    static Dictionary<string, string> Values(string dc, string po = "89AI76075", string qty = "2000", string lot = "1") => new()
    {
        ["P_NUMBER"] = "WHOH-750", ["MFG_PN"] = "750-11", ["PO"] = po, ["DC"] = dc, ["QTY"] = qty, ["LOT_ID"] = lot,
        ["CARTON_ID"] = "", ["PALLET_ID"] = "", ["REV"] = "H", ["VD_NAME"] = "Sigma Worldwide LLC", ["QR"] = ""
    };

    static Task<JsonElement> PrintRaw(HttpClient c, string token, int templateId, Dictionary<string, string> values, int cartons = 1, int? per = 2,
        string employee = "SVN0215", object? printer = null, int copies = 1, int? pcs = null) =>
        ToastFactory.PostAsync(c, token, "/walter-inbox/api/print", new
        {
            templateId, wo = "NM/MO/05104", values, cartons, copies, pcs, cartonsPerPallet = per, printer = printer ?? Http, employeeCode = employee
        });

    static async Task<JsonElement> Print(HttpClient c, string token, int templateId, Dictionary<string, string> values, int cartons = 1, int? per = 2, int? pcs = null,
        bool ok = true)
    {
        var res = await PrintRaw(c, token, templateId, values, cartons, per, pcs: pcs);
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        // Trình duyệt gửi agent / HTTP xong báo kết quả
        await ToastFactory.PostAsync(c, token, "/walter-inbox/api/log/result", new { ids = LogIds(res), ok, error = ok ? null : "agent tắt" });
        return res;
    }

    static List<string> CartonIds(JsonElement res) => res.GetProperty("cartonIds").EnumerateArray().Select(x => x.GetString()!).ToList();
    static List<int> LogIds(JsonElement res) => res.GetProperty("logIds").EnumerateArray().Select(x => x.GetInt32()).ToList();
    static string Zpl0(JsonElement res) => res.GetProperty("printed").GetProperty("agent").GetProperty("zpl").GetString()!;

    static async Task<List<JsonElement>> Recent(HttpClient c, string code) =>
        (await c.GetFromJsonAsync<JsonElement>("/walter-inbox/api/recent?code=" + code)).GetProperty("recent").EnumerateArray().ToList();

    static async Task<JsonElement> PoInfo(HttpClient c, string code, string po) =>
        (await c.GetFromJsonAsync<JsonElement>($"/walter-inbox/api/po?code={code}&po={po}")).GetProperty("info");

    static List<LabelPallet> Pallets(WebApplicationFactory<Program> app, string code, string po)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ToastDbContext>();
        return db.LabelPallets.AsNoTracking().Where(p => p.DefaultCode == code && p.Po == po).OrderBy(p => p.Id).ToList();
    }

    [Fact]
    public async Task Opens_wo_and_fills_from_viindoo()
    {
        using var app = App(factory, 5101, "WHOH-5101");
        var (c, _, _) = await StartAsync(app, "WHOH-5101");

        var res = await c.GetFromJsonAsync<JsonElement>("/walter-inbox/api/wo?wo=05101");

        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        var ctx = res.GetProperty("context");
        Assert.Equal("Walter Inbox", ctx.GetProperty("template").GetProperty("operation").GetString());
        var v = Vars(ctx);
        Assert.Equal("WHOH-5101", v["P_NUMBER"].GetProperty("value").GetString());
        Assert.Equal("750-11-001-015-03-500", v["MFG_PN"].GetProperty("value").GetString());
        Assert.Equal("2000", v["QTY"].GetProperty("value").GetString());
        Assert.Equal("input", v["QTY"].GetProperty("source").GetString());
        Assert.Equal(ToastClock.Now.ToString("yyMMdd"), v["DC"].GetProperty("value").GetString());
        Assert.Equal("input", v["LOT_ID"].GetProperty("source").GetString());
        Assert.Equal("auto", v["CARTON_ID"].GetProperty("source").GetString());
        Assert.Equal("template", v["REV"].GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, res.GetProperty("lastPo").ValueKind);
    }

    [Fact]
    public async Task Wo_without_template_reports_problem()
    {
        using var app = App(factory, 5102, "WHOH-5102");
        var c = app.CreateClient();

        var res = await c.GetFromJsonAsync<JsonElement>("/walter-inbox/api/wo?wo=05102");

        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.Equal(JsonValueKind.Null, res.GetProperty("context").ValueKind);
        Assert.Contains("Walter Inbox", res.GetProperty("problem").GetString());
    }

    [Fact]
    public async Task Ids_run_per_day_across_pos_and_pallets_follow_cartons_per_pallet()
    {
        using var app = App(factory, 5103, "WHOH-5103");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5103");

        // Xem trước: ID dự kiến, Lot Code = mã tuần của D/C (12/11/2026 → 4626), bỏ qua giá trị gửi lên
        var gen = await ToastFactory.PostAsync(c, token, "/walter-inbox/api/generate", new { templateId, values = Values("261112", lot: "  0001-0-0626 "), cartonsPerPallet = 2 });
        var gv = gen.GetProperty("values");
        Assert.Equal("C-261112-0001", gv.GetProperty("CARTON_ID").GetString());
        Assert.Equal("P-261112-0001", gv.GetProperty("PALLET_ID").GetString());
        Assert.Equal("4626", gv.GetProperty("LOT_ID").GetString());
        var qr = JsonDocument.Parse(gv.GetProperty("QR").GetString()!).RootElement;
        // QR: khoá = mã biến trong mẫu (người dùng chốt quay lại 04/12/2026), không có chính QR
        Assert.Equal("89AI76075", qr.GetProperty("PO").GetString());
        Assert.Equal("C-261112-0001", qr.GetProperty("CARTON_ID").GetString());
        Assert.Equal("WHOH-750", qr.GetProperty("P_NUMBER").GetString());
        Assert.Equal("4626", qr.GetProperty("LOT_ID").GetString());
        Assert.False(qr.TryGetProperty("Flex PN", out _));
        Assert.False(qr.TryGetProperty("QR", out _));

        // PO A: 3 thùng, 2 thùng / pallet → pallet 1 đủ 2, pallet 2 có 1
        var a = await Print(c, token, templateId, Values("261112"), cartons: 3);
        Assert.Equal(["C-261112-0001", "C-261112-0002", "C-261112-0003"], CartonIds(a));
        string zpl = Zpl0(a);
        Assert.Equal(3, zpl.Split("^XA").Length - 1);
        Assert.Contains("|C-261112-0001|P-261112-0001|H|4626|", zpl);
        Assert.Contains("|C-261112-0003|P-261112-0002|H|4626|", zpl);

        // PO B cùng ngày: số chạy tiếp (không trùng PO A), pallet riêng của PO B
        var b = await Print(c, token, templateId, Values("261112", po: "PO-B", lot: "2"), cartons: 2);
        Assert.Equal(["C-261112-0004", "C-261112-0005"], CartonIds(b));
        Assert.Contains("|C-261112-0004|P-261112-0003|H|4626|", Zpl0(b));

        // Hôm sau PO A: Carton ID đếm lại từ 0001 theo D/C mới; pallet 2 còn chỗ → giữ Pallet ID ngày thùng đầu
        var next = await Print(c, token, templateId, Values("261113", lot: "LOT-B3"), cartons: 2);
        Assert.Equal(["C-261113-0001", "C-261113-0002"], CartonIds(next));
        Assert.Contains("|C-261113-0001|P-261112-0002|H|4626|", Zpl0(next));
        // pallet 2 đủ → thùng 2 sang pallet mới, ngày theo D/C của thùng đó
        Assert.Contains("|C-261113-0002|P-261113-0001|H|4626|", Zpl0(next));

        var info = await PoInfo(c, "WHOH-5103", "89AI76075");
        Assert.Equal("P-261113-0001", info.GetProperty("pallet").GetProperty("palletId").GetString());
        Assert.Equal(1, info.GetProperty("pallet").GetProperty("cartons").GetInt32());
        Assert.Equal(2, info.GetProperty("capacity").GetInt32());
        Assert.Equal("4626", info.GetProperty("lot").GetString());
        Assert.Equal(5, info.GetProperty("printed").GetInt32());
        Assert.Equal(10000, info.GetProperty("printedPcs").GetInt32());

        // Pallet đủ đã tự chốt; mỗi PO tối đa 1 pallet đang mở
        var pallets = Pallets(app, "WHOH-5103", "89AI76075");
        Assert.Equal(["P-261112-0001", "P-261112-0002", "P-261113-0001"], pallets.Select(p => p.PalletId));
        Assert.Equal([2, 2, 1], pallets.Select(p => p.Cartons));
        Assert.Single(pallets, p => p.ClosedAt == null);
        Assert.Equal(LabelPallet.ClosedFull, pallets[0].ClosedBy);

        // Mở lại WO: tự điền PO đã in gần nhất của WO
        var wo = await c.GetFromJsonAsync<JsonElement>("/walter-inbox/api/wo?wo=05104");
        Assert.Equal("89AI76075", wo.GetProperty("lastPo").GetString());

        var r = (await Recent(c, "WHOH-5103")).Single(x => x.GetProperty("cartonId").GetString() == "C-261113-0001");
        Assert.Equal("4626", r.GetProperty("lotCode").GetString());
        Assert.Equal("P-261112-0002", r.GetProperty("palletId").GetString());
        Assert.Equal("Printed", r.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Pcs_split_into_full_cartons_and_one_remainder_carton()
    {
        using var app = App(factory, 5109, "WHOH-5109");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5109");

        // Xem trước thùng đầu theo số pcs: 300 pcs < 2000 → QTY 300
        var gen = await ToastFactory.PostAsync(c, token, "/walter-inbox/api/generate", new { templateId, values = Values("261206", po: "PO-LE"), cartonsPerPallet = 28, pcs = 300 });
        Assert.Equal("300", gen.GetProperty("values").GetProperty("QTY").GetString());

        // 6400 pcs, 2000 / thùng → 4 thùng: 3 × 2000 + 1 thùng lẻ 400
        var res = await Print(c, token, templateId, Values("261206", po: "PO-LE"), per: 28, pcs: 6400);
        Assert.Equal(4, CartonIds(res).Count);
        Assert.Equal([2000, 2000, 2000, 400], res.GetProperty("qtys").EnumerateArray().Select(x => x.GetInt32()));
        string zpl = Zpl0(res);
        Assert.Contains("|PO-LE|261206|2000|C-261206-0003|", zpl);
        Assert.Contains("|PO-LE|261206|400|C-261206-0004|", zpl);

        // Tách lô: 2100 pcs → 2000 + 100, in tiếp vào pallet đang mở
        var split = await Print(c, token, templateId, Values("261206", po: "PO-LE"), per: 28, pcs: 2100);
        Assert.Equal([2000, 100], split.GetProperty("qtys").EnumerateArray().Select(x => x.GetInt32()));
        var rows = await Recent(c, "WHOH-5109");
        Assert.Equal(100, rows.Single(r => r.GetProperty("cartonId").GetString() == "C-261206-0006").GetProperty("qty").GetInt32());
        Assert.Equal(8500, (await PoInfo(c, "WHOH-5109", "PO-LE")).GetProperty("printedPcs").GetInt32());
        Assert.Single(Pallets(app, "WHOH-5109", "PO-LE"));
    }

    [Fact]
    public async Task Rejects_bad_input()
    {
        using var app = App(factory, 5104, "WHOH-5104");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5104");

        Assert.Equal("DC", (await PrintRaw(c, token, templateId, Values("261340"))).GetProperty("field").GetString());
        Assert.Equal("QTY", (await PrintRaw(c, token, templateId, Values("261201", qty: "0"))).GetProperty("field").GetString());
        Assert.Equal("PO", (await PrintRaw(c, token, templateId, Values("261201", po: ""))).GetProperty("field").GetString());
        Assert.Equal("PO", (await PrintRaw(c, token, templateId, Values("261201", po: new string('9', 101)))).GetProperty("field").GetString());
        Assert.Equal("employee", (await PrintRaw(c, token, templateId, Values("261201"), employee: "SVN12")).GetProperty("field").GetString());
        Assert.Equal("PER_PALLET", (await PrintRaw(c, token, templateId, Values("261201"), per: null)).GetProperty("field").GetString());
        Assert.Equal("PER_PALLET", (await PrintRaw(c, token, templateId, Values("261201"), per: 0)).GetProperty("field").GetString());
        Assert.Equal("cartons", (await PrintRaw(c, token, templateId, Values("261201"), cartons: 201)).GetProperty("field").GetString());
        Assert.Equal("pcs", (await PrintRaw(c, token, templateId, Values("261201"), pcs: 2000 * 200 + 1)).GetProperty("field").GetString());
        Assert.Equal("pcs", (await PrintRaw(c, token, templateId, Values("261201"), pcs: 0)).GetProperty("field").GetString());

        // Không lần lỗi nào cấp số: thùng đầu tiên của ngày vẫn là 0001; Lot gửi lên bị bỏ qua, luôn = mã tuần của D/C
        var ok = await Print(c, token, templateId, Values("261201", lot: "2611-007"));
        Assert.Equal("C-261201-0001", CartonIds(ok)[0]);
        Assert.Contains("|4926|", Zpl0(ok));
    }

    [Fact]
    public async Task Failed_print_drops_ids_and_reprint_keeps_id()
    {
        using var app = App(factory, 5105, "WHOH-5105");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5105");

        // Agent / HTTP báo lỗi: 2 thùng chưa in → ID bỏ (không cấp lại), trả chỗ trên pallet
        var failed = await Print(c, token, templateId, Values("261202"), cartons: 2, ok: false);
        Assert.Equal(["C-261202-0001", "C-261202-0002"], CartonIds(failed));
        Assert.Equal(0, Pallets(app, "WHOH-5105", "89AI76075").Single().Cartons);

        var again = await Print(c, token, templateId, Values("261202"), cartons: 1);
        Assert.Equal("C-261202-0003", CartonIds(again)[0]);
        // Pallet trống cùng D/C dùng tiếp (không tạo pallet mới)
        Assert.Contains("|C-261202-0003|P-261202-0001|", Zpl0(again));
        int originalId = LogIds(again)[0];

        // In lại: cùng Carton ID, 1 dòng log mới, không cấp số, không chiếm chỗ pallet
        var reprint = await ToastFactory.PostAsync(c, token, $"/walter-inbox/api/log/{originalId}/reprint", new { copies = 2, printer = Http, employeeCode = "SVN0215" });
        Assert.True(reprint.GetProperty("success").GetBoolean(), reprint.ToString());
        Assert.Equal("C-261202-0003", CartonIds(reprint)[0]);
        Assert.Contains("C-261202-0003", Zpl0(reprint));
        var reprint2 = await ToastFactory.PostAsync(c, token, $"/walter-inbox/api/log/{LogIds(reprint)[0]}/reprint", new { copies = 1, printer = Http, employeeCode = "SVN0215" });
        Assert.True(reprint2.GetProperty("success").GetBoolean(), reprint2.ToString());
        await ToastFactory.PostAsync(c, token, "/walter-inbox/api/log/result", new { ids = LogIds(reprint).Concat(LogIds(reprint2)), ok = true });

        var rows = await Recent(c, "WHOH-5105");
        var reprints = rows.Where(r => r.GetProperty("reprintOfId").ValueKind == JsonValueKind.Number).ToList();
        Assert.Equal(2, reprints.Count);
        Assert.All(reprints, r => Assert.Equal(originalId, r.GetProperty("reprintOfId").GetInt32()));
        Assert.Equal(1, Pallets(app, "WHOH-5105", "89AI76075").Single().Cartons);

        var next = await Print(c, token, templateId, Values("261202"));
        Assert.Equal("C-261202-0004", CartonIds(next)[0]);

        // Không in lại được thùng in lỗi (ID đã bỏ)
        var bad = await ToastFactory.PostAsync(c, token, $"/walter-inbox/api/log/{LogIds(failed)[1]}/reprint", new { copies = 1, printer = Http, employeeCode = "SVN0215" });
        Assert.False(bad.GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task Failed_cartons_on_new_pallet_reopen_the_previous_pallet()
    {
        using var app = App(factory, 5110, "WHOH-5110");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5110");

        // Pallet 1 có 1 / 2 thùng; in 3 thùng: 1 vào pallet 1 (đủ, tự chốt), 2 vào pallet 2 → cả lô lỗi
        await Print(c, token, templateId, Values("261207"), cartons: 1);
        var failed = await Print(c, token, templateId, Values("261207"), cartons: 3, ok: false);
        Assert.Contains("|C-261207-0004|P-261207-0002|", Zpl0(failed));

        // Pallet 2 trống bị bỏ, pallet 1 mở lại (còn 1 chỗ): thùng sau lấp vào pallet 1
        var pallets = Pallets(app, "WHOH-5110", "89AI76075");
        Assert.Equal(LabelPallet.ClosedEmpty, pallets[1].ClosedBy);
        Assert.Null(pallets[0].ClosedAt);
        Assert.Equal(1, pallets[0].Cartons);
        var next = await Print(c, token, templateId, Values("261207"), cartons: 2);
        Assert.Contains("|C-261207-0005|P-261207-0001|", Zpl0(next));
        Assert.Contains("|C-261207-0006|P-261207-0003|", Zpl0(next));
    }

    [Fact]
    public async Task Close_pallet_starts_a_new_pallet()
    {
        using var app = App(factory, 5111, "WHOH-5111");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5111");
        object Close(string? palletId) => new { code = "WHOH-5111", po = "PO-CL", palletId, employeeCode = "SVN0215" };

        var none = await ToastFactory.PostAsync(c, token, "/walter-inbox/api/pallet/close", Close(null));
        Assert.False(none.GetProperty("success").GetBoolean());

        await Print(c, token, templateId, Values("261208", po: "PO-CL"), cartons: 3, per: 24);
        // Pallet đang mở đã đổi (người in thấy pallet khác): không chốt nhầm
        var stale = await ToastFactory.PostAsync(c, token, "/walter-inbox/api/pallet/close", Close("P-261208-9999"));
        Assert.False(stale.GetProperty("success").GetBoolean());
        var closed = await ToastFactory.PostAsync(c, token, "/walter-inbox/api/pallet/close", Close("P-261208-0001"));
        Assert.True(closed.GetProperty("success").GetBoolean(), closed.ToString());
        Assert.Equal(3, closed.GetProperty("cartons").GetInt32());
        Assert.Equal(JsonValueKind.Null, closed.GetProperty("info").GetProperty("pallet").ValueKind);

        var next = await Print(c, token, templateId, Values("261208", po: "PO-CL"), cartons: 1, per: 24);
        Assert.Contains("|C-261208-0004|P-261208-0002|", Zpl0(next));
        Assert.Equal("SVN0215", Pallets(app, "WHOH-5111", "PO-CL")[0].ClosedBy);
    }

    [Fact]
    public async Task Server_tcp_batch_tracks_and_cancel_drops_unprinted_ids()
    {
        using var printer = new FakeZebra();
        using var app = App(factory, 5106, "WHOH-5106");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5106");
        var target = new { mode = "server", source = "manual", ip = "127.0.0.1", port = printer.Port };

        var res = await PrintRaw(c, token, templateId, Values("261203"), cartons: 10, per: 40, printer: target, copies: 2);
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        await WaitAsync(() => printer.Received.Any(r => r.Contains("^XA")));
        string zpl = printer.Received.Single(r => r.Contains("^XA"));
        Assert.Equal(10, zpl.Split("^XA").Length - 1);
        Assert.Contains("C-261203-0010", zpl);
        Assert.Contains("^PQ2,0,1,Y^XZ", zpl);

        printer.Formats = 6;
        printer.Remaining = 1;
        var status = await ToastFactory.PostAsync(c, token, "/walter-inbox/api/printer/status", target);
        Assert.Equal(6, status.GetProperty("formats").GetInt32());

        // Còn 6 format chưa xử lý → 4 thùng đã in (thùng đang in dở tính là đã in), 6 thùng huỷ
        var cancel = await ToastFactory.PostAsync(c, token, "/walter-inbox/api/job/cancel", new { ids = LogIds(res), printer = target });
        Assert.True(cancel.GetProperty("success").GetBoolean(), cancel.ToString());
        Assert.Equal(4, cancel.GetProperty("printed").GetInt32());
        Assert.Equal(10, cancel.GetProperty("total").GetInt32());
        await WaitAsync(() => printer.Received.Any(r => r.Contains("~JA")));

        var rows = await Recent(c, "WHOH-5106");
        Assert.Equal(4, rows.Count(r => r.GetProperty("status").GetString() == "Printed"));
        Assert.Equal(6, rows.Count(r => r.GetProperty("status").GetString() == "Cancelled"));
        Assert.Equal(4, Pallets(app, "WHOH-5106", "89AI76075").Single().Cartons);

        // In nốt: ID mới (00011..), cùng pallet
        printer.Formats = 0;
        printer.Remaining = 0;
        var rest = await PrintRaw(c, token, templateId, Values("261203"), cartons: 6, per: 40, printer: target);
        Assert.True(rest.GetProperty("success").GetBoolean(), rest.ToString());
        Assert.Equal("C-261203-0011", CartonIds(rest)[0]);
        Assert.Equal("C-261203-0016", CartonIds(rest)[^1]);
        Assert.Equal(10, Pallets(app, "WHOH-5106", "89AI76075").Single().Cartons);

        // Server TCP không kết nối được: ID bỏ, báo lỗi
        var dead = new { mode = "server", source = "manual", ip = "127.0.0.1", port = 1 };
        var failed = await PrintRaw(c, token, templateId, Values("261203"), cartons: 2, per: 40, printer: dead);
        Assert.False(failed.GetProperty("success").GetBoolean());
        Assert.Equal(10, Pallets(app, "WHOH-5106", "89AI76075").Single().Cartons);
        var after = await Print(c, token, templateId, Values("261203"), per: 40);
        Assert.Equal("C-261203-0019", CartonIds(after)[0]);
    }

    /// <summary>
    /// Kiểm chứng an toàn (04/12/2026, người dùng yêu cầu): nhiều máy in cùng lúc, 2 PO cùng ngày → mọi Carton ID / Pallet ID khác nhau, số liên tục,
    /// không pallet nào vượt số thùng / pallet, mỗi PO tối đa 1 pallet đang mở, số thùng trên pallet khớp log.
    /// </summary>
    [Fact]
    public async Task Concurrent_prints_on_two_pos_never_share_an_id()
    {
        using var app = App(factory, 5112, "WHOH-5112");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5112");

        var tasks = Enumerable.Range(0, 12).Select(i =>
            PrintRaw(c, token, templateId, Values("261209", po: i % 2 == 0 ? "PO-X" : "PO-Y"), cartons: 5, per: 7)).ToList();
        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.True(r.GetProperty("success").GetBoolean(), r.ToString()));
        var ids = results.SelectMany(CartonIds).ToList();
        Assert.Equal(60, ids.Count);
        Assert.Equal(60, ids.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 60).Select(n => $"C-261209-{n:0000}"), ids.OrderBy(x => x));

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ToastDbContext>();
        var pallets = db.LabelPallets.AsNoTracking().Where(p => p.DefaultCode == "WHOH-5112").ToList();
        var logs = db.LabelPrintLogs.AsNoTracking().Where(l => l.DefaultCode == "WHOH-5112").ToList();
        Assert.Equal(pallets.Count, pallets.Select(p => p.PalletId).Distinct().Count());
        foreach (var po in new[] { "PO-X", "PO-Y" })
        {
            var mine = pallets.Where(p => p.Po == po).ToList();
            Assert.Equal(30, mine.Sum(p => p.Cartons));
            Assert.Equal(5, mine.Count); // 7 + 7 + 7 + 7 + 2
            Assert.Single(mine, p => p.ClosedAt == null);
        }
        Assert.All(pallets, p =>
        {
            Assert.InRange(p.Cartons, 1, p.Capacity);
            Assert.Equal(p.Cartons, logs.Count(l => l.LabelPalletId == p.Id));
            // Mọi thùng trên pallet cùng PO, cùng Pallet ID
            Assert.All(logs.Where(l => l.LabelPalletId == p.Id), l => { Assert.Equal(p.Po, l.Po); Assert.Equal(p.PalletId, l.PalletId); });
        });
    }

    // Chốt chặn cuối ở DB: không lưu được 2 thùng cùng Carton ID / 2 pallet cùng Pallet ID / 2 pallet đang mở cho 1 PO
    [Fact]
    public async Task Database_rejects_duplicate_ids()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ToastDbContext>();
        LabelPallet Pallet(string id, bool open = false) => new()
        {
            Project = "Walter Inbox", PalletId = id, Po = "PO-DUP", DefaultCode = "WHOH-DUP", Capacity = 10, DateCode = "261210",
            CreatedBy = "SVN0215", CreatedAt = ToastClock.Now, ClosedAt = open ? null : ToastClock.Now
        };
        LabelPrintLog Carton(LabelPallet p, string id) => new()
        {
            Project = "Walter Inbox", DefaultCode = "WHOH-DUP", CartonId = id, PalletId = p.PalletId, LabelPallet = p, EmployeeCode = "SVN0215",
            PrintedAt = ToastClock.Now, Status = LabelPrintStatus.Cancelled
        };

        var pallet = Pallet("P-261210-0001");
        db.LabelPrintLogs.Add(Carton(pallet, "C-261210-0001"));
        await db.SaveChangesAsync();

        db.LabelPrintLogs.Add(Carton(pallet, "C-261210-0001"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        db.LabelPallets.Add(Pallet("P-261210-0001"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        db.LabelPallets.Add(Pallet("P-261210-0002", open: true));
        await db.SaveChangesAsync();
        db.LabelPallets.Add(Pallet("P-261210-0003", open: true));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Admin_lists_pallets_traces_and_exports()
    {
        using var app = App(factory, 5108, "WHOH-5108");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5108");
        await Print(c, token, templateId, Values("261205", po: "PO-ADM"), cartons: 3, per: 2);
        var (admin, _) = await ToastFactory.LoginAsync(app, "/admin/walter-inbox");

        var list = await admin.GetFromJsonAsync<JsonElement>("/admin/walter-inbox/api");
        var mine = list.GetProperty("data").EnumerateArray().Where(r => r.GetProperty("po").GetString() == "PO-ADM").ToList();
        Assert.Equal(2, mine.Count);
        var first = mine.Single(r => r.GetProperty("palletId").GetString() == "P-261205-0001");
        Assert.Equal(2, first.GetProperty("cartons").GetInt32());
        Assert.Equal(4000, first.GetProperty("pcs").GetInt32());
        Assert.Equal("4926", first.GetProperty("lots")[0].GetString());
        Assert.False(first.GetProperty("open").GetBoolean());

        var detail = await admin.GetFromJsonAsync<JsonElement>($"/admin/walter-inbox/api/{first.GetProperty("id").GetInt32()}");
        Assert.Equal(2, detail.GetProperty("rows").GetArrayLength());

        // Truy xuất: Lot (mã tuần) → 3 thùng / 2 pallet; Carton ID → pallet + lot; PO
        var byLot = (await admin.GetFromJsonAsync<JsonElement>("/admin/walter-inbox/api/search?q=4926")).GetProperty("rows").EnumerateArray().Where(r => r.GetProperty("po").GetString() == "PO-ADM").ToList();
        Assert.Equal(3, byLot.Count);
        Assert.Equal(2, byLot.Select(r => r.GetProperty("palletId").GetString()).Distinct().Count());
        var byCarton = (await admin.GetFromJsonAsync<JsonElement>("/admin/walter-inbox/api/search?q=C-261205-0003")).GetProperty("rows").EnumerateArray().Single();
        Assert.Equal("P-261205-0002", byCarton.GetProperty("palletId").GetString());
        Assert.Equal("4926", byCarton.GetProperty("lotCode").GetString());
        Assert.Equal(3, (await admin.GetFromJsonAsync<JsonElement>("/admin/walter-inbox/api/search?q=PO-ADM")).GetProperty("rows").GetArrayLength());

        // CSV packing list theo truy xuất + theo pallet
        var csv = await admin.GetStringAsync("/admin/walter-inbox/api/csv?q=PO-ADM");
        var lines = csv.TrimStart('﻿').Trim().Split('\n');
        Assert.StartsWith("PO,Flex PN,Pallet ID,Carton ID,Lot Code", lines[0]);
        Assert.Equal(4, lines.Length);
        Assert.Contains("P-261205-0002,C-261205-0003,4926", lines[3]);
        var palletCsv = await admin.GetStringAsync($"/admin/walter-inbox/api/csv?id={first.GetProperty("id").GetInt32()}");
        Assert.Equal(3, palletCsv.TrimStart('﻿').Trim().Split('\n').Length);

        Assert.Contains("href=\"/admin/walter-inbox\"", await admin.GetStringAsync("/admin/walter-inbox"));
    }

    [Fact]
    public async Task Admin_reprints_a_carton_and_counts_printed_copies()
    {
        using var app = App(factory, 5113, "WHOH-5113");
        var (c, token, templateId) = await StartAsync(app, "WHOH-5113");
        var printed = await Print(c, token, templateId, Values("261211", po: "PO-RP"), cartons: 2, per: 2);
        var failed = await Print(c, token, templateId, Values("261211", po: "PO-RP"), cartons: 1, per: 2, ok: false);
        int id = LogIds(printed)[0];
        var (admin, atoken) = await ToastFactory.LoginAsync(app, "/admin/walter-inbox");
        Assert.Contains("lp-config-modal", await admin.GetStringAsync("/admin/walter-inbox"));

        // Xem trước In lại: 1 bản lần đầu, hình tem, mẫu chưa sửa
        var info = await admin.GetFromJsonAsync<JsonElement>($"/admin/walter-inbox/api/log/{id}/reprint");
        Assert.True(info.GetProperty("success").GetBoolean(), info.ToString());
        Assert.Equal(JsonValueKind.Null, info.GetProperty("error").ValueKind);
        Assert.Equal("C-261211-0001", info.GetProperty("row").GetProperty("cartonId").GetString());
        Assert.Equal(1, info.GetProperty("copies").GetProperty("total").GetInt32());
        Assert.False(info.GetProperty("templateChanged").GetBoolean());
        Assert.True(info.GetProperty("preview").GetProperty("success").GetBoolean());

        // In lại 2 bản rồi 3 bản từ admin (HTTP: trình duyệt báo kết quả); người in = tài khoản admin
        foreach (int n in new[] { 2, 3 })
        {
            var r = await ToastFactory.PostAsync(admin, atoken, $"/admin/walter-inbox/api/log/{id}/reprint", new { copies = n, printer = Http });
            Assert.True(r.GetProperty("success").GetBoolean(), r.ToString());
            Assert.Equal("C-261211-0001", CartonIds(r)[0]);
            Assert.Contains("C-261211-0001", Zpl0(r));
            var ok = await ToastFactory.PostAsync(admin, atoken, "/admin/walter-inbox/api/log/result", new { ids = LogIds(r), ok = true });
            Assert.True(ok.GetProperty("success").GetBoolean());
        }
        // In lại báo lỗi: không tính bản
        var bad = await ToastFactory.PostAsync(admin, atoken, $"/admin/walter-inbox/api/log/{id}/reprint", new { copies = 5, printer = Http });
        await ToastFactory.PostAsync(admin, atoken, "/admin/walter-inbox/api/log/result", new { ids = LogIds(bad), ok = false, error = "agent tắt" });
        // Admin không báo lỗi được cho thùng gốc (không làm bỏ ID)
        var notMine = await ToastFactory.PostAsync(admin, atoken, "/admin/walter-inbox/api/log/result", new { ids = new[] { LogIds(printed)[1] }, ok = false, error = "x" });
        Assert.False(notMine.GetProperty("success").GetBoolean());
        Assert.Equal(2, Pallets(app, "WHOH-5113", "PO-RP").Sum(p => p.Cartons));

        var row = (await admin.GetFromJsonAsync<JsonElement>("/admin/walter-inbox/api/search?q=C-261211-0001")).GetProperty("rows").EnumerateArray().Single();
        var copies = row.GetProperty("copies");
        Assert.Equal(6, copies.GetProperty("total").GetInt32());
        Assert.Equal(1, copies.GetProperty("first").GetInt32());
        Assert.Equal(2, copies.GetProperty("reprints").GetInt32());
        Assert.Equal([2, 3], copies.GetProperty("reprintCopies").EnumerateArray().Select(x => x.GetInt32()).ToList());
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ToastDbContext>();
            var logs = db.LabelPrintLogs.Where(l => l.ReprintOfId == id).OrderBy(l => l.Id).ToList();
            Assert.Equal(3, logs.Count);
            Assert.All(logs, l => Assert.Equal(WalterInboxService.AdminEmployee, l.EmployeeCode));
            Assert.All(logs, l => Assert.Equal("Admin admin", l.EmployeeName));
            Assert.Equal(LabelPrintStatus.Error, logs[2].Status);

            // Mẫu tem sửa sau lần in → cảnh báo
            var t = db.LabelTemplates.Single(x => x.Id == templateId);
            t.UpdatedAt = DateTime.Now.AddMinutes(5);
            db.SaveChanges();
        }
        info = await admin.GetFromJsonAsync<JsonElement>($"/admin/walter-inbox/api/log/{id}/reprint");
        Assert.True(info.GetProperty("templateChanged").GetBoolean());
        // Lịch sử in: lần đầu + 3 lần in lại (lần cuối lỗi), cũ trước
        var history = info.GetProperty("history").EnumerateArray().ToList();
        Assert.Equal(4, history.Count);
        Assert.Equal(JsonValueKind.Null, history[0].GetProperty("reprintOfId").ValueKind);
        Assert.Equal([1, 2, 3, 5], history.Select(h => h.GetProperty("copies").GetInt32()).ToList());
        Assert.Equal("Admin admin", history[1].GetProperty("employeeName").GetString());
        Assert.Equal(LabelPrintStatus.Error, history[3].GetProperty("status").GetString());
        Assert.Equal("agent tắt", history[3].GetProperty("printError").GetString());

        // Thùng in lỗi (ID bỏ): không in lại được
        var dropped = await admin.GetFromJsonAsync<JsonElement>($"/admin/walter-inbox/api/log/{LogIds(failed)[0]}/reprint");
        Assert.Contains("ID này đã bỏ", dropped.GetProperty("error").GetString());
        var refused = await ToastFactory.PostAsync(admin, atoken, $"/admin/walter-inbox/api/log/{LogIds(failed)[0]}/reprint", new { copies = 1, printer = Http });
        Assert.False(refused.GetProperty("success").GetBoolean());
    }

    // Lot Code = mã tuần WWYY của D/C, cùng cách tính với POP (WEEKNUM(ngày, 2)): đầu / cuối năm
    [Theory]
    [InlineData("261204", "4926")]
    [InlineData("261112", "4626")]
    [InlineData("260101", "0126")]
    [InlineData("260104", "0126")] // Chủ nhật: còn tuần 1
    [InlineData("260105", "0226")] // thứ Hai: sang tuần 2
    [InlineData("261231", "5326")]
    [InlineData("270101", "0127")]
    public void Lot_is_week_code_of_date_code(string dc, string lot) => Assert.Equal(lot, WalterInboxService.LotOf(dc));

    static async Task WaitAsync(Func<bool> done)
    {
        for (int i = 0; i < 50 && !done(); i++) await Task.Delay(100);
        Assert.True(done());
    }
}
