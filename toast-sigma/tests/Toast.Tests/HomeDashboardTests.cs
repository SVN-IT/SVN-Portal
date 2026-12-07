using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Toast.Web.Data;
using Toast.Web.Features.Package;
using Toast.Web.Features.Station;

namespace Toast.Tests;

/// <summary>Trang chủ admin: Kế hoạch / Dashboard (bảng Sigma-Dashboard), Log nhập (mọi status), In tem (box Toast), KQSX Viindoo theo phiên,
/// trong 1 ngày sản xuất (ca 08:00 / 20:00: 08:00 D → 08:00 D+1) hoặc 1 ca.</summary>
public class HomeDashboardTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    static readonly DateTime Day = new(2031, 3, 5);

    // Ca cố định (không phụ thuộc appsettings.json ở máy): Ngày 08:00–20:00, Đêm 20:00–08:00
    readonly WebApplicationFactory<Program> app = factory.WithWebHostBuilder(b =>
    {
        b.UseSetting("Toast:Shifts:0:Name", "Ngày");
        b.UseSetting("Toast:Shifts:0:Start", "08:00");
        b.UseSetting("Toast:Shifts:0:End", "20:00");
        b.UseSetting("Toast:Shifts:0:CloseAt", "00:00");
        b.UseSetting("Toast:Shifts:1:Name", "Đêm");
        b.UseSetting("Toast:Shifts:1:Start", "20:00");
        b.UseSetting("Toast:Shifts:1:End", "08:00");
        b.UseSetting("Toast:Shifts:1:CloseAt", "12:00");
    });

    [Fact]
    public async Task Rows_combine_all_sources_for_the_day()
    {
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ToastDbContext>();
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "ProductMapping" ("product_id", "Operation") VALUES (7341, 'Toast-TG3PU'), (7900, 'Twist-840123');
                INSERT INTO "SVN_Production_result_Viindoo" ("Date_time", "Operation", "Type_value", "Shift", "Time1", "Time2", "Time3", "Time4", "Time5") VALUES
                  ('20310305', 'Toast-TG3PU', 'Target', 'Day', 100, 100, 100, 100, 100),
                  ('20310305', 'Toast-TG3PU', 'Production Qty', 'Day', 50, 30, NULL, 0, 0),
                  ('20310305', 'Twist-840123', 'Target', 'Day', 200, 0, 0, 0, 0),
                  ('20310305', 'Twist-840123', 'Production Qty', 'Day', 40, 0, 0, 0, 0),
                  ('20310305', 'Astro-X', 'Production Qty', 'Night', 7, 0, 0, 0, 0),
                  ('20310304', 'Toast-TG3PU', 'Production Qty', 'Day', 999, 0, 0, 0, 0);
                """);
            db.Products.Add(new Toast.Web.Features.Product.Product { ProductId = 7341, DefaultCode = "FG-TRO-CE-0007-00", Name = "Pouch", PcsPerBox = 10, CreatedAt = Day });
            db.ProductionInputLogs.AddRange(
                new ProductionInputLog { ProductId = 7341, ProductQty = 83, DateFinished = Day.AddHours(10), MasterWoCode = "NM/MO/06387", Status = ProductionInputLog.ToastStatus },
                new ProductionInputLog { ProductId = 7900, ProductQty = 40, DateFinished = Day.AddHours(9), MasterWoCode = "NM/MO/05000", Status = "Not synchronized" },
                // Ca đêm sau 00:00 vẫn thuộc ngày D; trước 08:00 ngày D và từ 08:00 D+1 thì không
                new ProductionInputLog { ProductId = 7341, ProductQty = 5, DateFinished = Day.AddDays(1).AddHours(2), Status = ProductionInputLog.ToastStatus },
                new ProductionInputLog { ProductId = 7341, ProductQty = 300, DateFinished = Day.AddHours(7), Status = ProductionInputLog.ToastStatus },
                new ProductionInputLog { ProductId = 7341, ProductQty = 500, DateFinished = Day.AddDays(1).AddHours(8), Status = ProductionInputLog.ToastStatus });
            Package Box(int no, DateTime? printed) => new()
            {
                WoName = "NM/MO/06387", WoGroup = "NM/MO/06387", ProductId = 7341, DefaultCode = "FG-TRO-CE-0007-00", PackageNo = no, Qty = 10, Capacity = 10,
                Status = PackageStatus.Closed, CreatedAt = Day, ClosedAt = Day.AddHours(9), PrintedAt = printed
            };
            // Ca ngày: đẩy lúc 00:00 hôm sau vẫn tính vào ngày D (theo giờ mở phiên)
            var day = new Session
            {
                WoName = "NM/MO/06387", WoGroup = "NM/MO/06387", ProductId = 7341, DefaultCode = "FG-TRO-CE-0007-00", Status = SessionStatus.Ended,
                StartedAt = Day.AddHours(8.5), EndedAt = Day.AddDays(1), PushStatus = PushStatus.Done, PushQty = 73, PushedAt = Day.AddDays(1)
            };
            // Ca đêm: kết thúc nhưng chưa đẩy (chế độ Tay)
            var night = new Session
            {
                WoName = "NM/MO/06387", WoGroup = "NM/MO/06387", ProductId = 7341, DefaultCode = "FG-TRO-CE-0007-00", Status = SessionStatus.Ended,
                StartedAt = Day.AddHours(20.5), EndedAt = Day.AddDays(1).AddHours(12), PushStatus = PushStatus.Pending
            };
            // Phiên hôm trước, đẩy trong ngày D: không tính
            var before = new Session
            {
                WoName = "NM/MO/06387", WoGroup = "NM/MO/06387", ProductId = 7341, DefaultCode = "FG-TRO-CE-0007-00", Status = SessionStatus.Ended,
                StartedAt = Day.AddHours(-3), EndedAt = Day.AddHours(9), PushStatus = PushStatus.Done, PushQty = 999, PushedAt = Day.AddHours(9)
            };
            db.Sessions.AddRange(day, night, before);
            await db.SaveChangesAsync();
            db.Packages.AddRange(Enumerable.Range(1, 7).Select(i => Box(i, Day.AddHours(9))).Append(Box(8, null)));
            var nightBox = Box(9, Day.AddDays(1).AddHours(1));
            nightBox.ClosedAt = Day.AddDays(1).AddHours(1);
            nightBox.SessionId = night.Id;
            db.Packages.Add(nightBox);
            await db.SaveChangesAsync();
        }

        var (client, _) = await ToastFactory.LoginAsync(app, "/admin");
        var res = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/admin/api/dashboard?date=2031-03-05"));
        Assert.Equal("2031-03-05T08:00", res.GetProperty("from").GetString());
        Assert.Equal("2031-03-06T08:00", res.GetProperty("to").GetString());
        Assert.True(res.GetProperty("success").GetBoolean(), res.ToString());
        Assert.Empty(res.GetProperty("warnings").EnumerateArray());
        var rows = res.GetProperty("rows").EnumerateArray().ToDictionary(r => r.GetProperty("operation").GetString() ?? "");

        var toast = rows["Toast-TG3PU"];
        Assert.True(toast.GetProperty("isToast").GetBoolean());
        Assert.Equal("Toast", toast.GetProperty("project").GetString());
        Assert.Equal("FG-TRO-CE-0007-00", toast.GetProperty("defaultCode").GetString());
        Assert.Equal(500, toast.GetProperty("target").GetDouble());
        Assert.Equal(80, toast.GetProperty("dashQty").GetDouble()); // ngày khác (999) không tính
        Assert.Equal(88, toast.GetProperty("logQty").GetDouble());  // log Toast (status Toast) có tính, cả 02:00 hôm sau
        Assert.Equal(90, toast.GetProperty("printQty").GetInt32());
        Assert.Equal(9, toast.GetProperty("printBoxes").GetInt32());
        Assert.Equal(1, toast.GetProperty("notPrinted").GetInt32());
        Assert.Equal(73, toast.GetProperty("viindooQty").GetInt32()); // theo phiên, không theo giờ đẩy
        Assert.Equal(1, toast.GetProperty("pendingSessions").GetInt32());
        Assert.Equal(10, toast.GetProperty("pendingPcs").GetInt32());
        Assert.Equal("NM/MO/06387", Assert.Single(toast.GetProperty("wos").EnumerateArray()).GetString());

        var twist = rows["Twist-840123"];
        Assert.False(twist.GetProperty("isToast").GetBoolean());
        Assert.Equal(40, twist.GetProperty("logQty").GetDouble());
        Assert.Equal(JsonValueKind.Null, twist.GetProperty("printQty").ValueKind); // không đọc log in Twist

        Assert.Equal(7, rows["Astro-X"].GetProperty("dashQty").GetDouble());

        // Ca Đêm: 20:00 D → 08:00 D+1
        var nightRes = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/admin/api/dashboard?date=2031-03-05&shift=%C4%90%C3%AAm"));
        Assert.Equal("Đêm", nightRes.GetProperty("shift").GetString());
        var nightRow = nightRes.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("operation").GetString() == "Toast-TG3PU");
        Assert.Equal(5, nightRow.GetProperty("logQty").GetDouble());
        Assert.Equal(10, nightRow.GetProperty("printQty").GetInt32());
        Assert.Equal(0, nightRow.GetProperty("viindooQty").GetInt32());
        Assert.Equal(1, nightRow.GetProperty("pendingSessions").GetInt32());
        Assert.Equal(500, nightRow.GetProperty("target").GetDouble()); // Kế hoạch / Dashboard vẫn cả ngày

        var bad = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/admin/api/dashboard?date=05/03/2031"));
        Assert.False(bad.GetProperty("success").GetBoolean());
        var badShift = JsonSerializer.Deserialize<JsonElement>(await client.GetStringAsync("/admin/api/dashboard?date=2031-03-05&shift=Chiều"));
        Assert.Contains("Không có ca", badShift.GetProperty("error").GetString());
    }
}
