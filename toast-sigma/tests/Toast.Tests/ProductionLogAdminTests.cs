using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Toast.Web.Data;
using Toast.Web.Features.Package;

namespace Toast.Tests;

/// <summary>Màn Log sản lượng /admin/production-log: xem theo ngày, sửa product_qty + date_finished, xoá (bỏ id khỏi box Toast).</summary>
public class ProductionLogAdminTests(ToastFactory factory) : IClassFixture<ToastFactory>
{
    const string Api = "/admin/production-log/api";

    [Fact]
    public async Task List_edit_and_delete_rows()
    {
        var (client, token) = await factory.LoginAsync("/admin/production-log");
        Assert.Contains("js/production-log/production-log.js", await client.GetStringAsync("/admin/production-log"));

        var day = new DateTime(2026, 3, 17);
        int toastId, otherId, prevId, pkgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ToastDbContext>();
            var toast = new ProductionInputLog { ProductId = 4301, ProductQty = 8, DateFinished = day.AddHours(9), WoCode = "NM/MO/04301", Status = ProductionInputLog.ToastStatus };
            var prev = new ProductionInputLog { ProductId = 4301, ProductQty = 2, DateFinished = day.AddHours(8), WoCode = "NM/MO/04301", Status = ProductionInputLog.ToastStatus };
            var other = new ProductionInputLog { ProductId = 4302, ProductQty = 50, DateFinished = day.AddHours(10), WoCode = "NM/MO/04302", Status = "Not synchronized" };
            var outside = new ProductionInputLog { ProductId = 4302, ProductQty = 1, DateFinished = day.AddDays(1), WoCode = "NM/MO/04302", Status = "Not synchronized" };
            db.ProductionInputLogs.AddRange(toast, prev, other, outside);
            await db.SaveChangesAsync();
            var pkg = new Package
            {
                WoName = "NM/MO/04301", WoGroup = "NM/MO/04301", ProductId = 4301, DefaultCode = "PN-4301", PackageNo = 1, Qty = 10, Capacity = 10,
                Status = PackageStatus.Closed, CreatedAt = ToastClock.Now, ClosedAt = ToastClock.Now, InputLogId = toast.Id, InputLogPrevIds = prev.Id.ToString()
            };
            db.Packages.Add(pkg);
            await db.SaveChangesAsync();
            (toastId, otherId, prevId, pkgId) = (toast.Id, other.Id, prev.Id, pkg.Id);
        }

        var list = await client.GetFromJsonAsync<JsonElement>($"{Api}?from=2026-03-17&to=2026-03-17");
        var rows = list.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(3, rows.Count);
        var t = rows.Single(r => r.GetProperty("id").GetInt32() == toastId);
        Assert.True(t.GetProperty("box").GetProperty("current").GetBoolean());
        Assert.False(rows.Single(r => r.GetProperty("id").GetInt32() == prevId).GetProperty("box").GetProperty("current").GetBoolean());
        Assert.Equal(JsonValueKind.Null, rows.Single(r => r.GetProperty("id").GetInt32() == otherId).GetProperty("box").ValueKind);
        Assert.Equal(4, (await client.GetFromJsonAsync<JsonElement>($"{Api}?from=2026-03-17&to=2026-03-18")).GetProperty("data").GetArrayLength());

        // Sửa dòng không phải Toast: qty + giờ
        var bad = await ToastFactory.PostAsync(client, token, $"{Api}/{otherId}", new { qty = -1, dateFinished = "2026-03-17 10:00:00" });
        Assert.Equal("qty", bad.GetProperty("field").GetString());
        bad = await ToastFactory.PostAsync(client, token, $"{Api}/{otherId}", new { qty = 5, dateFinished = "17/03/2026" });
        Assert.Equal("date", bad.GetProperty("field").GetString());
        var ok = await ToastFactory.PostAsync(client, token, $"{Api}/{otherId}", new { qty = 45.5, dateFinished = "2026-03-17 11:22:33" });
        Assert.True(ok.GetProperty("success").GetBoolean(), ok.ToString());

        // Xoá dòng đã chốt của box: box bỏ id đó, giữ dòng đang ghi
        Assert.True((await ToastFactory.PostAsync(client, token, $"{Api}/{prevId}/delete", new { })).GetProperty("success").GetBoolean());
        Assert.True((await ToastFactory.PostAsync(client, token, $"{Api}/{toastId}/delete", new { })).GetProperty("success").GetBoolean());
        Assert.False((await ToastFactory.PostAsync(client, token, $"{Api}/{toastId}/delete", new { })).GetProperty("success").GetBoolean());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ToastDbContext>();
            var o = await db.ProductionInputLogs.AsNoTracking().SingleAsync(l => l.Id == otherId);
            Assert.Equal(45.5m, o.ProductQty);
            Assert.Equal(new DateTime(2026, 3, 17, 11, 22, 33), o.DateFinished);
            var pkg = await db.Packages.AsNoTracking().SingleAsync(p => p.Id == pkgId);
            Assert.Null(pkg.InputLogId);
            Assert.Null(pkg.InputLogPrevIds);
        }
    }
}
