using Microsoft.EntityFrameworkCore;
using SigmaHub.Web.Features.Tools;

namespace SigmaHub.Web.Data;

/// <summary>
/// Sample tools for the SQLite dev DB only, so the main page can be looked at before the admin screen exists.
/// Enabled by <c>Hub:DevSeed = true</c> and called from Program.cs only when ConnectionStrings:HubSqlite is set,
/// so it never runs against SQL Server. Does nothing when the Tools table already has rows.
/// </summary>
public static class DevSeed
{
    public const string ConfigKey = "Hub:DevSeed";

    /// <summary>Returns the number of tools inserted (0 when the table was not empty).</summary>
    public static int Run(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HubDbContext>();
        if (!db.Database.IsSqlite())
            throw new InvalidOperationException("DevSeed chỉ chạy trên SQLite dev.");
        if (db.Tools.Any())
            return 0;

        var now = HubClock.Now;
        Tool T(string name, string icon, string color, string? group, int order, bool isPublic = true, bool active = true,
            string? nameEn = null, string? groupEn = null) => new()
            {
                Name = name,
                NameEn = nameEn,
                GroupNameEn = groupEn,
                Url = "https://example.com/" + Uri.EscapeDataString(name.ToLowerInvariant().Replace(' ', '-')),
                Icon = icon,
                Color = color,
                GroupName = group,
                SortOrder = order,
                IsPublic = isPublic,
                IsActive = active,
                CreatedAt = now,
                UpdatedAt = now,
                UpdatedBy = "seed",
            };
        ToolAccess Grant(string kind, string value, string label) =>
            new() { Kind = kind, Value = value, Label = label, CreatedAt = now, CreatedBy = "seed" };

        var tools = new List<Tool>
        {
            T("Toast", "tabler-barcode", "orange", "Sản xuất", 1, groupEn: "Production"),
            T("Kế hoạch sản xuất", "tabler-calendar-event", "blue", "Sản xuất", 2, nameEn: "Production plan"),
            T("Kiểm tra chất lượng", "tabler-checklist", "green", "sản xuất ", 3, nameEn: "Quality check"),
            T("Báo cáo sản lượng", "tabler-chart-bar", "purple", "Báo cáo", 1, nameEn: "Output report", groupEn: "Reports"),
            T("Dashboard xưởng", "tabler-device-desktop-analytics", "indigo", "Báo cáo", 2, nameEn: "Factory dashboard"),
            T("Đăng ký nghỉ phép", "tabler-beach", "teal", "Nhân sự", 1, nameEn: "Leave request", groupEn: "HR"),
            T("Bảng lương", "tabler-cash", "pink", "Nhân sự", 2, isPublic: false, nameEn: "Payslip"),
            T("Sổ tay quy trình", "tabler-book", "cyan", null, 1, nameEn: "Process handbook"),
            T("Góp ý", "tabler-message-circle", "yellow", "", 2, nameEn: "Feedback"),
            T("Danh bạ nội bộ", "tabler-address-book", "lime", "khác", 3, nameEn: "Company directory"),
            T("Tool đã tắt", "tabler-lock", "gray", null, 9, active: false),
        };
        // Non-public samples: visible only to these grants (dev has no Viindoo, so they stay hidden locally).
        tools[6].Access.Add(Grant(ToolAccessKinds.Department, "1", "Phòng ban mẫu"));
        tools[6].Access.Add(Grant(ToolAccessKinds.Employee, "SVN0001", "Nhân viên mẫu"));

        db.Tools.AddRange(tools);
        db.SaveChanges();
        return tools.Count;
    }
}
