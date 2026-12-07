using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;

namespace Toast.Tests;

/// <summary>
/// POP in n bản bằng ^PQ n (1 format), xem tiến độ / huỷ qua ~HS / ~PP / ~JA / ~PS khi in Server TCP (02/12/2026, người dùng chốt).
/// </summary>
public class PopPrintJobTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    [Fact]
    public void Quantity_replaces_pq_in_last_format_only()
    {
        const string zpl = "^XA~TA000^PR4,4~SD20^JUS^XZ\n^XA^PW1181^FDX^FS^PQ1,0,1,Y\n^XZ";
        Assert.Equal("^XA~TA000^PR4,4~SD20^JUS^XZ\n^XA^PW1181^FDX^FS^PQ150,0,1,Y^XZ", ZplQuantity.Set(zpl, 150));
        Assert.Equal("^XA^FDX^FS^PQ3,0,1,Y^XZ", ZplQuantity.Set("^XA^FDX^FS^XZ", 3));
    }

    [Fact]
    public void Parses_host_status()
    {
        var s = ZebraStatus.Parse(FakeZebra.HostStatus(paused: true, formats: 2, remaining: 63))!;
        Assert.True(s.Paused);
        Assert.False(s.PaperOut);
        Assert.Equal(2, s.Formats);
        Assert.Equal(63, s.Remaining);
        Assert.Null(ZebraStatus.Parse("rác"));
    }

    [Fact]
    public async Task Prints_with_pq_and_cancel_logs_printed_count()
    {
        using var printer = new FakeZebra();
        using var app = ViindooStub.Use(factory, (_, _) => "[]", b => b.UseSetting("LabelTemplateOptions:Operations:1:Value", "POP"));
        var (admin, adminToken) = await ToastFactory.LoginAsync(app, "/admin/label-template");
        var template = await ToastFactory.PostAsync(admin, adminToken, "/admin/label-template/api", new
        {
            defaultCode = "POPJOB01", type = "Carton", operation = "POP", size = "4x4", dpi = 300,
            zplData = "^XA^FD{P_NUMBER}^FS^FDP.O.#{PO}^FS^FD{WEEK_CODE}^FS^PQ1,0,1,Y^XZ",
            variables = new[] { new { key = "P_NUMBER", value = "POPJOB01" } }
        });
        Assert.True(template.GetProperty("success").GetBoolean(), template.ToString());
        var c = app.CreateClient();
        string token = ToastFactory.Token(await c.GetStringAsync("/pop"));
        var list = await c.GetFromJsonAsync<JsonElement>("/pop/api/templates");
        int templateId = list.GetProperty("templates").EnumerateArray().Single(t => t.GetProperty("defaultCode").GetString() == "POPJOB01").GetProperty("id").GetInt32();
        var target = new { mode = "server", source = "manual", ip = "127.0.0.1", port = printer.Port };

        var res = await ToastFactory.PostAsync(c, token, "/pop/api/print", new
        {
            templateId, values = new Dictionary<string, string> { ["P_NUMBER"] = "POPJOB01", ["PO"] = "136047", ["WEEK_CODE"] = "4926" },
            copies = 100, printer = target, employeeCode = "SVN0215"
        });
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        await WaitAsync(() => printer.Received.Any(r => r.Contains("^XA")));
        string zpl = printer.Received.Single(r => r.Contains("^XA"));
        Assert.Equal(1, CountOf(zpl, "^XA")); // 1 format, không gửi lặp 100 lần
        Assert.Contains("^PQ100,0,1,Y^XZ", zpl);

        printer.Remaining = 63;
        var status = await ToastFactory.PostAsync(c, token, "/pop/api/printer/status", target);
        Assert.Equal(63, status.GetProperty("remaining").GetInt32());

        var cancel = await ToastFactory.PostAsync(c, token, $"/pop/api/log/{res.GetProperty("logId").GetInt32()}/cancel", target);
        Assert.True(cancel.GetProperty("success").GetBoolean(), cancel.ToString());
        Assert.Equal(37, cancel.GetProperty("printed").GetInt32());
        await WaitAsync(() => printer.Received.Any(r => r.Contains("~JA")) && printer.Received.Count(r => r.Contains("~PS")) >= 1);

        var recent = (await c.GetFromJsonAsync<JsonElement>("/pop/api/recent?code=POPJOB01")).GetProperty("recent").EnumerateArray().Single();
        Assert.Equal("Cancelled", recent.GetProperty("status").GetString());
        Assert.Equal(37, recent.GetProperty("copies").GetInt32());
        Assert.Equal("Huỷ: in 37/100", recent.GetProperty("printError").GetString());
    }

    static int CountOf(string s, string part) => (s.Length - s.Replace(part, "").Length) / part.Length;

    static async Task WaitAsync(Func<bool> done)
    {
        for (int i = 0; i < 50 && !done(); i++) await Task.Delay(100);
        Assert.True(done());
    }
}
