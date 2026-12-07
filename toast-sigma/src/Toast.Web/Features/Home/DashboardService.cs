using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Toast.Web.Data;
using Toast.Web.Features.Station;

namespace Toast.Web.Features.Home;

// Trang chủ admin /admin (27/11/2026, người dùng chốt): cùng cơ chế dashboard Twist của SVN-Portal (TwistController.GetDashboardData)
// cho mọi dự án, theo **ngày sản xuất** (ShiftRules.ProductionDay: 08:00 D → 08:00 D+1, ca đêm thuộc D) hoặc 1 ca của ngày đó.
// Mỗi dòng = 1 Operation của ProductMapping (product_id → Operation), so: Kế hoạch / Dashboard = SVN_Production_result_Viindoo
// (Date_time = D, Target / Production Qty, Time1..5, đúng bảng Sigma-Dashboard đọc; chọn ca thì vẫn cả ngày) · Log nhập = SVN_ProductionInputLogs
// theo date_finished trong khung, mọi status (Twist chỉ lấy Not synchronized / Synchronized nên bỏ sót log Toast) · In tem = box Toast đóng trong khung
// (không đọc SVN_PrintLogTwist: dự án Toast Pouch / Sling) · KQSX Viindoo = theo **phiên** (giờ mở phiên trong khung), không theo giờ đẩy (chốt ca sáng
// hôm sau vẫn tính đúng ngày làm): PushQty phiên Done / Checked + phiên đã kết thúc chưa đẩy (Chờ đẩy / Chưa nhập / Lỗi / Lệch: số phiên, pcs box đã đóng). Chỉ đọc. 2 bảng ngoài đọc bằng SQL có CAST (không khai báo entity, không biết chắc kiểu cột); đọc lỗi thì báo, vẫn hiện số Toast.
public sealed class DashboardService(ToastDbContext db, IReadOnlyList<ShiftOptions>? shifts)
{
    public sealed class Row
    {
        public string Project { get; set; } = "";
        public string? Operation { get; set; }
        public string? DefaultCode { get; set; }
        public List<int> ProductIds { get; } = [];
        public List<string> Wos { get; } = [];
        public bool IsToast { get; set; }
        public double Target { get; set; }
        public double DashQty { get; set; }
        public double LogQty { get; set; }
        public int LogCount { get; set; }
        // Chỉ sản phẩm Toast (có ở màn Sản phẩm), dự án khác = null
        public int? PrintQty { get; set; }
        public int? PrintBoxes { get; set; }
        public int? NotPrinted { get; set; }
        public int? ViindooQty { get; set; }
        public int? PendingSessions { get; set; }
        public int? PendingPcs { get; set; }
    }

    public sealed record Result(DateTime Date, DateTime From, DateTime To, string? Shift, List<ShiftRules.Window> Shifts, List<Row> Rows, List<string> Warnings);

    public const string NoOperation = "Chưa có Operation";

    static readonly string[] NotPushed = [PushStatus.Pending, PushStatus.Off, PushStatus.Error, PushStatus.Mismatch];

    // shift = tên ca (trống = cả ngày sản xuất); ca không có trong cấu hình thì báo lỗi
    public async Task<Result> LoadAsync(DateTime date, string? shift = null)
    {
        var (from, to, windows) = ShiftRules.ProductionDay(shifts, date);
        var warnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(shift))
        {
            var w = windows.FirstOrDefault(x => x.Name.Equals(shift.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Không có ca {shift} trong cấu hình ca (màn Cài đặt).");
            (from, to, shift) = (w.From, w.To, w.Name);
        }
        else shift = null;

        var mapping = await TryRead("ProductMapping", warnings, ReadMappingAsync);
        var results = await TryRead("SVN_Production_result_Viindoo", warnings, () => ReadResultsAsync(from));

        var logs = await db.ProductionInputLogs.AsNoTracking()
            .Where(l => l.DateFinished >= from && l.DateFinished < to)
            .Select(l => new { l.ProductId, l.ProductQty, l.MasterWoCode, l.WoCode })
            .ToListAsync();
        var boxes = await db.Packages.AsNoTracking()
            .Where(p => p.Status == Package.PackageStatus.Closed && p.ClosedAt >= from && p.ClosedAt < to)
            .Select(p => new { p.ProductId, p.DefaultCode, p.WoGroup, p.Qty, p.PrintedAt, p.PrintError })
            .ToListAsync();
        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => s.StartedAt >= from && s.StartedAt < to && s.Status == SessionStatus.Ended && s.PushStatus != null && s.PushStatus != PushStatus.Skipped)
            .Select(s => new { s.Id, s.ProductId, s.PushQty, s.PushStatus, s.WoGroup })
            .ToListAsync();
        var pendingIds = sessions.Where(s => NotPushed.Contains(s.PushStatus)).Select(s => (int?)s.Id).ToList();
        var pendingPcs = await db.Packages.AsNoTracking()
            .Where(p => pendingIds.Contains(p.SessionId) && p.Status == Package.PackageStatus.Closed)
            .GroupBy(p => p.SessionId).Select(g => new { Id = g.Key!.Value, Qty = g.Sum(p => p.Qty) })
            .ToDictionaryAsync(x => x.Id, x => x.Qty);
        var products = await db.Products.AsNoTracking().Select(p => new { p.ProductId, p.DefaultCode }).ToListAsync();
        var toastCodes = products.GroupBy(p => p.ProductId).ToDictionary(g => g.Key, g => g.First().DefaultCode);

        var opByPid = new Dictionary<int, string>();
        foreach (var (pid, op) in mapping ?? []) opByPid.TryAdd(pid, op);

        var rows = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
        Row RowOf(int? pid, string? op)
        {
            if (op == null && pid != null) opByPid.TryGetValue(pid.Value, out op);
            string key = op ?? "#" + pid;
            if (!rows.TryGetValue(key, out var row))
            {
                rows[key] = row = new Row { Operation = op, Project = op == null ? NoOperation : ProjectOf(op) };
            }
            if (pid != null && !row.ProductIds.Contains(pid.Value))
            {
                row.ProductIds.Add(pid.Value);
                if (toastCodes.TryGetValue(pid.Value, out string? code))
                {
                    row.IsToast = true;
                    row.DefaultCode ??= code;
                    row.PrintQty ??= 0;
                    row.PrintBoxes ??= 0;
                    row.NotPrinted ??= 0;
                    row.ViindooQty ??= 0;
                    row.PendingSessions ??= 0;
                    row.PendingPcs ??= 0;
                }
            }
            return row;
        }
        void AddWo(Row row, string? wo)
        {
            if (!string.IsNullOrWhiteSpace(wo) && wo.Contains('/') && !row.Wos.Contains(wo.Trim())) row.Wos.Add(wo.Trim());
        }

        foreach (var r in results ?? [])
        {
            var row = RowOf(null, r.Operation);
            if (r.Type.Equals("Target", StringComparison.OrdinalIgnoreCase)) row.Target += r.Qty;
            else row.DashQty += r.Qty;
        }
        // Operation có trong mapping: gắn product_id để biết dòng nào là sản phẩm Toast
        foreach (var (pid, op) in opByPid)
            if (rows.TryGetValue(op, out var row) && toastCodes.ContainsKey(pid)) RowOf(pid, op);

        foreach (var l in logs)
        {
            var row = RowOf(l.ProductId, null);
            row.LogQty += (double)(l.ProductQty ?? 0);
            row.LogCount++;
            AddWo(row, string.IsNullOrWhiteSpace(l.MasterWoCode) ? l.WoCode : l.MasterWoCode);
        }
        foreach (var b in boxes)
        {
            var row = RowOf(b.ProductId, null);
            row.IsToast = true;
            row.DefaultCode ??= b.DefaultCode;
            row.PrintQty = (row.PrintQty ?? 0) + b.Qty;
            row.PrintBoxes = (row.PrintBoxes ?? 0) + 1;
            row.NotPrinted = (row.NotPrinted ?? 0) + (b.PrintedAt == null || b.PrintError != null ? 1 : 0);
            row.ViindooQty ??= 0;
            row.PendingSessions ??= 0;
            row.PendingPcs ??= 0;
            AddWo(row, b.WoGroup);
        }
        foreach (var s in sessions)
        {
            var row = RowOf(s.ProductId, null);
            row.IsToast = true;
            row.PrintQty ??= 0;
            row.PrintBoxes ??= 0;
            row.NotPrinted ??= 0;
            if (NotPushed.Contains(s.PushStatus))
            {
                row.PendingSessions = (row.PendingSessions ?? 0) + 1;
                row.PendingPcs = (row.PendingPcs ?? 0) + pendingPcs.GetValueOrDefault(s.Id);
                row.ViindooQty ??= 0;
            }
            else row.ViindooQty = (row.ViindooQty ?? 0) + (s.PushQty ?? 0);
            row.PendingSessions ??= 0;
            row.PendingPcs ??= 0;
            AddWo(row, s.WoGroup);
        }

        var list = rows.Values
            .OrderBy(r => r.IsToast ? 0 : 1).ThenBy(r => r.Project).ThenBy(r => r.Operation ?? r.DefaultCode)
            .ToList();
        return new Result(date.Date, from, to, shift, windows, list, warnings);
    }

    // "Toast-FG-TRO-CE-0007-00" → Toast; "Twist–840…" (gạch dài) cũng tách được
    public static string ProjectOf(string operation)
    {
        int i = operation.IndexOfAny(['-', '–', '—', ' ']);
        return (i > 0 ? operation[..i] : operation).Trim();
    }

    async Task<T?> TryRead<T>(string table, List<string> warnings, Func<Task<T>> read) where T : class
    {
        try
        {
            return await read();
        }
        catch (Exception ex)
        {
            warnings.Add($"Không đọc được bảng {table}: {ex.Message}");
            return null;
        }
    }

    async Task<List<(int, string)>> ReadMappingAsync()
    {
        var list = new List<(int, string)>();
        await QueryAsync("SELECT product_id, Operation FROM ProductMapping WHERE Operation IS NOT NULL", null, r =>
        {
            if (int.TryParse(Convert.ToString(r.GetValue(0))?.Trim(), out int pid))
            {
                string op = (Convert.ToString(r.GetValue(1)) ?? "").Trim();
                if (op.Length > 0) list.Add((pid, op));
            }
        });
        return list;
    }

    sealed record ResultLine(string Operation, string Type, double Qty);

    async Task<List<ResultLine>> ReadResultsAsync(DateTime date)
    {
        var list = new List<ResultLine>();
        const string sql = """
            SELECT Operation, Type_value,
                   SUM(COALESCE(CAST(Time1 AS float), 0) + COALESCE(CAST(Time2 AS float), 0) + COALESCE(CAST(Time3 AS float), 0)
                     + COALESCE(CAST(Time4 AS float), 0) + COALESCE(CAST(Time5 AS float), 0))
            FROM SVN_Production_result_Viindoo
            WHERE Date_time = @d AND Type_value IN ('Target', 'Production Qty') AND Operation IS NOT NULL
            GROUP BY Operation, Type_value
            """;
        await QueryAsync(sql, date.ToString("yyyyMMdd"), r =>
        {
            string op = (Convert.ToString(r.GetValue(0)) ?? "").Trim();
            if (op.Length > 0)
                list.Add(new ResultLine(op, (Convert.ToString(r.GetValue(1)) ?? "").Trim(), r.IsDBNull(2) ? 0 : Convert.ToDouble(r.GetValue(2))));
        });
        return list;
    }

    async Task QueryAsync(string sql, string? date, Action<DbDataReader> read)
    {
        var conn = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.CommandTimeout = 15;
            if (date != null)
            {
                var p = cmd.CreateParameter();
                p.ParameterName = "@d";
                p.Value = date;
                cmd.Parameters.Add(p);
            }
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync()) read(reader);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
