using Microsoft.EntityFrameworkCore;
using PrintApp.Data;

namespace PrintApp.Services;

// Nguồn DUY NHẤT đọc SM_Sakura_ProductVariant/SM_Sakura_ProductionLine — thay cho hardcode rải
// rác trước đây ở SakuraService.Variants/VariantColorMap, ZplTemplates.CartonColorMeta,
// ViidooService.ValidColors, và check "line != '0' && line != '1'". KHÔNG cache — mỗi lần gọi
// query thẳng DB (bảng chỉ vài chục dòng, chi phí không đáng kể so với lợi ích "sửa DB là thấy
// hiệu lực ngay lập tức, không có gì phải giải thích thêm khi có sự cố"). Đăng ký Scoped (dùng
// chung AppDbContext theo request) trong Program.cs.
//
// Các hàm trả về ĐÚNG SHAPE (Dictionary/array) như hằng số cũ trước khi xoá — caller chỉ cần thêm
// "await" và đổi nguồn, phần logic xử lý sau đó giữ NGUYÊN không đổi (yêu cầu gốc: không đổi logic
// nghiệp vụ, chỉ đổi nguồn dữ liệu).
public class SerialConfigService
{
    private readonly AppDbContext _db;
    public SerialConfigService(AppDbContext db) => _db = db;

    // Variant Code (VD "00") -> Color Name (VD "Blue") — thay SakuraService.VariantColorMap.
    public async Task<IReadOnlyDictionary<string, string>> GetVariantColorMapAsync() =>
        await _db.ProductVariants.AsNoTracking()
            .Where(v => v.IsActive)
            .ToDictionaryAsync(v => v.VariantCode, v => v.ColorName, StringComparer.OrdinalIgnoreCase);

    // (Variant, Color) — thay SakuraService.Variants.
    public async Task<IReadOnlyList<(string Variant, string Color)>> GetVariantsAsync() =>
        (await _db.ProductVariants.AsNoTracking()
            .Where(v => v.IsActive)
            .Select(v => new { v.VariantCode, v.ColorName })
            .ToListAsync())
        .Select(v => (v.VariantCode, v.ColorName))
        .ToList();

    // (Variant, Color, Description, DefaultProductionLine) — dùng cho /api/sakura/config/variants:
    // JS tự suy ra màu dot/badge từ Description, và dùng DefaultProductionLine để set line mặc định
    // khi chọn màu (VD Shibo = "1") — không hardcode variant code trong JS.
    public async Task<IReadOnlyList<(string Variant, string Color, string Description, string DefaultProductionLine)>> GetVariantsWithDescriptionAsync() =>
        (await _db.ProductVariants.AsNoTracking()
            .Where(v => v.IsActive)
            .Select(v => new { v.VariantCode, v.ColorName, v.Description, v.DefaultProductionLine })
            .ToListAsync())
        .Select(v => (v.VariantCode, v.ColorName, v.Description, v.DefaultProductionLine))
        .ToList();

    // Color Name -> (SkuPvId, Description, Ean) — thay ZplTemplates.CartonColorMeta.
    public async Task<IReadOnlyDictionary<string, (string SkuPvId, string Description, string Ean)>> GetColorMetaMapAsync() =>
        (await _db.ProductVariants.AsNoTracking()
            .Where(v => v.IsActive)
            .Select(v => new { v.ColorName, v.SkuPvId, v.Description, v.Ean })
            .ToListAsync())
        .ToDictionary(
            v => v.ColorName,
            v => (v.SkuPvId, v.Description, v.Ean ?? ""),
            StringComparer.OrdinalIgnoreCase);

    // EAN -> Color Name — dùng cho luồng Quick Check SN (SnLabelQuick.cshtml): trang đó KHÔNG
    // tra Work Order/Odoo nữa, màu mong đợi lấy thẳng từ EAN quét được đối chiếu với bảng này
    // (nguồn EAN<->Color duy nhất, xem SM_Sakura_ProductVariant_CreateTable.sql). null nếu EAN
    // không khớp dòng active nào (chưa cấu hình, hoặc gõ/quét sai).
    public async Task<string?> TryResolveColorFromEanAsync(string ean)
    {
        string trimmed = (ean ?? "").Trim();
        if (trimmed.Length == 0) return null;
        return await _db.ProductVariants.AsNoTracking()
            .Where(v => v.IsActive && v.Ean != null && v.Ean == trimmed)
            .Select(v => v.ColorName)
            .FirstOrDefaultAsync();
    }

    // Tên màu hợp lệ (để dò trong mô tả sản phẩm Odoo) — thay ViidooService.ValidColors.
    public async Task<IReadOnlyList<string>> GetActiveColorNamesAsync() =>
        await _db.ProductVariants.AsNoTracking()
            .Where(v => v.IsActive)
            .Select(v => v.ColorName)
            .ToListAsync();

    // Danh sách line active — dùng cho dropdown UI thay vì hardcode "0"/"1".
    public async Task<IReadOnlyList<(string Identifier, string Name)>> GetProductionLinesAsync() =>
        (await _db.ProductionLines.AsNoTracking()
            .Where(l => l.IsActive)
            .OrderBy(l => l.LineIdentifier)
            .Select(l => new { l.LineIdentifier, l.LineName })
            .ToListAsync())
        .Select(l => (l.LineIdentifier, l.LineName))
        .ToList();

    // Thay check hardcode "line != '0' && line != '1'" ở SakuraService.GenerateNextSerialsAsync.
    public async Task<bool> IsValidProductionLineAsync(string line) =>
        await _db.ProductionLines.AsNoTracking()
            .AnyAsync(l => l.IsActive && l.LineIdentifier == line);
}
