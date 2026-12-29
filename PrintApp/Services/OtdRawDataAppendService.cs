using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// Ghi dữ liệu Sakura vào bảng OTD_RawData (chung bảng với hệ thống CŨ của khách hàng — bảng đó
// đang chứa data đồng bộ từ hệ thống cũ, xem OtdRawData.cs) — KHÔNG chạy job nền, append NGAY lúc
// pallet được Confirm Xuất kho thật (xem PmcWarehouseService.ConfirmOutboundAsync — đó là lúc
// SHIPPING_DATE mới thực sự có giá trị, xem SigmaProductDataService).
//
// 1 ngày (SyncTargetDate) có thể nhiều "trang" (PageNumber) nếu vượt 1000 dòng — trang cuối cùng
// của hôm nay CHƯA đủ 1000 thì append tiếp vào, đủ rồi thì mở trang mới. Dùng transaction
// Serializable (giống pattern PmcWarehouseService.ConfirmOutboundAsync) để 2 lần Confirm Xuất kho
// gần như đồng thời không ghi đè mất dữ liệu của nhau.
public class OtdRawDataAppendService
{
    private readonly AppDbContext _db;
    private const int PageSize = 1000;

    public OtdRawDataAppendService(AppDbContext db) => _db = db;

    // targetDate: null (mặc định) = hành vi hiện tại, ghi vào trang của "hôm nay" (ngày lúc gọi
    // append thật, xem PmcWarehouseService.ConfirmOutboundAsync). Truyền vào NGÀY CỤ THỂ khi cần
    // ghi vào đúng trang của 1 ngày trong quá khứ — dùng bởi OtdRawDataReportService.BackfillAsync
    // để backfill đúng vào SyncTargetDate của ngày đang soát, KHÔNG phải ngày bấm Backfill.
    public async Task AppendAsync(List<SigmaProductDataItem> newItems, DateTime? targetDate = null)
    {
        if (newItems.Count == 0) return;

        DateTime today = (targetDate ?? SakuraService.ChinaNow()).Date;

        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var todayRows = await _db.OtdRawDatas
                    .Where(r => r.SyncTargetDate == today)
                    .OrderBy(r => r.PageNumber)
                    .ToListAsync();

                var lastPage = todayRows.OrderByDescending(r => r.PageNumber).FirstOrDefault();
                // Trang cuối cùng bị hỏng JSON (không parse được) -> KHÔNG được coi là "rỗng" rồi ghi
                // đè lên (sẽ xoá mất dữ liệu thật đã có) — đánh dấu coi như trang đó đã "đầy", ép mở
                // trang mới ngay, giữ nguyên trang hỏng để sau này còn dò lại được.
                bool lastPageCorrupted = lastPage != null && !TryDeserializeData(lastPage.RawJsonContent, out _);
                var currentData = lastPage != null && !lastPageCorrupted ? DeserializeDataOrEmpty(lastPage.RawJsonContent) : new List<SigmaProductDataItem>();
                int nextPageNumber = lastPage?.PageNumber ?? 0;
                if (lastPageCorrupted) lastPage = null; // ép nhánh dưới mở trang mới thay vì đụng vào trang hỏng

                int offset = 0;
                while (offset < newItems.Count)
                {
                    if (lastPage == null || currentData.Count >= PageSize)
                    {
                        nextPageNumber++;
                        currentData = new List<SigmaProductDataItem>();
                        lastPage = new OtdRawData { SyncTargetDate = today, PageNumber = nextPageNumber };
                        _db.OtdRawDatas.Add(lastPage);
                    }

                    int space = PageSize - currentData.Count;
                    int take = Math.Min(space, newItems.Count - offset);
                    currentData.AddRange(newItems.Skip(offset).Take(take));
                    offset += take;

                    lastPage.RawJsonContent = SerializePage(currentData);
                    lastPage.SyncDate = SakuraService.ChinaNow();

                    if (currentData.Count >= PageSize)
                        lastPage = null; // ép mở trang mới ở vòng lặp sau nếu còn dữ liệu chưa ghi hết
                }

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return;
            }
            catch (Exception ex) when (attempt < maxRetries && IsTransientConflict(ex))
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                await Task.Delay(50 * attempt); // dãn cách nhẹ, tránh các lần retry cùng đâm lại nhau
                continue;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        throw new InvalidOperationException("Không thể ghi vào OTD_RawData do tranh chấp đồng thời quá nhiều lần, vui lòng thử lại.");
    }

    // Deadlock (1205), hết thời gian chờ khoá (1222), xung đột serializable (3960) — cả lỗi thô
    // SqlException LẪN lỗi bị EF Core bọc lại thành DbUpdateException lúc SaveChangesAsync đều phải
    // bắt được (duyệt cả chuỗi InnerException).
    private static bool IsTransientConflict(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is SqlException sqlEx && (sqlEx.Number == 1205 || sqlEx.Number == 1222 || sqlEx.Number == 3960))
                return true;
        }
        return false;
    }

    private static bool TryDeserializeData(string json, out List<SigmaProductDataItem> data)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var dataEl = doc.RootElement.GetProperty("body").GetProperty("Data");
            data = JsonSerializer.Deserialize<List<SigmaProductDataItem>>(dataEl.GetRawText()) ?? new();
            return true;
        }
        catch (Exception)
        {
            data = new();
            return false;
        }
    }

    private static List<SigmaProductDataItem> DeserializeDataOrEmpty(string json) =>
        TryDeserializeData(json, out var data) ? data : new();

    // Field TotalRowCount/TotalPageCount lưu trong TỪNG trang KHÔNG dùng để phản hồi API (API tự
    // tính lại đúng bằng cách gộp Data từ mọi trang liên quan lúc đọc, xem
    // SigmaProductDataService) — ở đây chỉ ghi tạm cho có, giữ đúng shape JSON.
    private static string SerializePage(List<SigmaProductDataItem> data) =>
        JsonSerializer.Serialize(new SigmaProductDataResponse
        {
            Header = new SigmaProductDataHeader { Code = 200, Desc = "ok" },
            Body = new SigmaProductDataBody
            {
                TotalRowCount = data.Count,
                TotalPageCount = 1,
                Data = data,
                HANDLE_TIME = null,
                SERVER_TIME = SakuraService.ChinaNow().ToString("yyyy-MM-dd HH:mm:ss.fff")
            }
        });
}
