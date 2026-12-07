using Microsoft.EntityFrameworkCore;

namespace Toast.Web.Data;

/// <summary>
/// Kiểm tra server còn ghi được dữ liệu (icon mạng ở trạm /toast, màn /pop): kết nối được DB và chạy được 1 câu trong 3 giây.
/// Kết nối riêng (không qua EF): mất DB thì mỗi lần ping không in khối lỗi EF ra log server.
/// </summary>
public static class DbHealth
{
    public static async Task<bool> CheckAsync(ToastDbContext db)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            // Chuỗi kết nối gốc (GetConnectionString): ConnectionString của kết nối SQL Server đã mở bị bỏ mật khẩu.
            // Chạy hẳn 1 câu: kết nối lấy từ pool có thể đã chết mà mở vẫn "được"
            string cs = db.Database.GetConnectionString() is { Length: > 0 } c ? c : throw new InvalidOperationException("Chưa cấu hình DB.");
            await using var conn = (System.Data.Common.DbConnection)Activator.CreateInstance(db.Database.GetDbConnection().GetType(), cs)!;
            await conn.OpenAsync(cts.Token);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1";
            await cmd.ExecuteScalarAsync(cts.Token);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
