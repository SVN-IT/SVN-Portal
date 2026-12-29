using Microsoft.EntityFrameworkCore;
using PrintApp.Data;
using PrintApp.Models;

namespace PrintApp.Services;

// Đọc/ghi ma trận Role x FeatureKey (SM_Sakura_RolePermission) — dùng bởi RequireFeatureAttribute
// (check mỗi request) và AdminController (trang /admin/permissions). Đăng ký Singleton + tự cache
// trong bộ nhớ (bảng chỉ vài chục dòng, không cần Redis) để tránh query DB trên MỌI request khi
// 1 trang gọi hàng chục API liên tiếp — refresh mỗi 30s hoặc ngay sau khi Admin lưu (SaveAsync tự
// invalidate). Vì là Singleton nên KHÔNG inject AppDbContext (scoped) trực tiếp — phải tự mở
// scope qua IServiceScopeFactory mỗi lần cần chạm DB.
public class RolePermissionService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private Dictionary<(string Role, string FeatureKey), bool> _cache = new();
    private DateTime _cacheLoadedAtUtc = DateTime.MinValue;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);

    public RolePermissionService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    // Role "Admin" luôn được phép mọi FeatureKey — hardcode ở đây, KHÔNG lưu trong DB/UI, để
    // Admin không bao giờ tự khoá quyền của chính mình qua /admin/permissions.
    public async Task<bool> IsAllowedAsync(string role, string featureKey)
    {
        if (string.IsNullOrEmpty(role)) return false;
        if (string.Equals(role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)) return true;

        var cache = await GetCacheAsync();
        return cache.TryGetValue((role, featureKey), out var allowed) && allowed;
    }

    public async Task<List<SakuraRolePermission>> GetAllAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.SakuraRolePermissions.AsNoTracking()
            .OrderBy(x => x.FeatureKey).ThenBy(x => x.Role)
            .ToListAsync();
    }

    // Lưu toàn bộ ma trận Admin vừa submit (upsert từng ô Role x FeatureKey), rồi refresh cache
    // ngay để áp dụng tức thì cho các request tiếp theo — không đợi hết TTL 30s.
    public async Task SaveAsync(Dictionary<(string Role, string FeatureKey), bool> updates, string? updatedBy)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var existing = await db.SakuraRolePermissions.ToListAsync();
        var now = SakuraService.VietnamNow().AddHours(1);

        foreach (var kv in updates)
        {
            var (role, featureKey) = kv.Key;
            var row = existing.FirstOrDefault(x => x.Role == role && x.FeatureKey == featureKey);
            if (row == null)
            {
                db.SakuraRolePermissions.Add(new SakuraRolePermission
                {
                    Role = role,
                    FeatureKey = featureKey,
                    IsAllowed = kv.Value,
                    UpdatedAt = now,
                    UpdatedBy = updatedBy
                });
            }
            else
            {
                row.IsAllowed = kv.Value;
                row.UpdatedAt = now;
                row.UpdatedBy = updatedBy;
            }
        }
        await db.SaveChangesAsync();

        InvalidateCache();
    }

    public void InvalidateCache() => _cacheLoadedAtUtc = DateTime.MinValue;

    private async Task<Dictionary<(string, string), bool>> GetCacheAsync()
    {
        if (DateTime.UtcNow - _cacheLoadedAtUtc < CacheTtl) return _cache;

        await _refreshLock.WaitAsync();
        try
        {
            if (DateTime.UtcNow - _cacheLoadedAtUtc < CacheTtl) return _cache; // double-check sau khi chờ lock

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rows = await db.SakuraRolePermissions.AsNoTracking().ToListAsync();

            _cache = rows.ToDictionary(x => (x.Role, x.FeatureKey), x => x.IsAllowed);
            _cacheLoadedAtUtc = DateTime.UtcNow;
            return _cache;
        }
        finally
        {
            _refreshLock.Release();
        }
    }
}
