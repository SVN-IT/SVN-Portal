using Toast.Web.Data;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Toast.Web.Features.Account;
using Toast.Web.Features.LabelTemplate;
using Toast.Web.Features.Station;
using Toast.Web.Features.Viindoo;

namespace Toast.Web.Features.Settings;

/// <summary>
/// Màn Cài đặt: đọc / ghi thẳng appsettings.json trong thư mục app (người dùng chốt 17/11/2026; Toast:SettingsFile đổi file, chỉ để test).
/// Chỉ đụng các mục của trang (Toast: công tắc trạm, PIN, AdminUsers, TestWo; LabelTemplateOptions; ViindooProjects:Projects), còn lại giữ nguyên
/// (comment // trong file bị mất khi ghi, người dùng chấp nhận). Trước khi ghi sao lưu appsettings.json.bak-yyyyMMdd-HHmmss, giữ 5 bản.
/// App đọc các mục này bằng IOptionsMonitor nên ghi xong là nhận (file watcher). Mục nào bị nguồn cấu hình đứng sau đè (appsettings.Production.json,
/// user-secrets, biến môi trường...) thì trang cảnh báo: sửa ở đây không có tác dụng.
/// </summary>
public sealed class SettingsService(IConfiguration configuration, IWebHostEnvironment env, ILogger<SettingsService> logger)
{
    const int KeepBackups = 5;
    static readonly SemaphoreSlim WriteLock = new(1, 1);
    static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // giữ chữ tiếng Việt dễ đọc
        PropertyNamingPolicy = null
    };

    // Các mục của trang (đường dẫn cấu hình) để kiểm tra bị đè
    static readonly string[] Keys =
    [
        "Toast:PushProduction", "Toast:WriteDashboardLog", "Toast:RequireLeaderPin", "Toast:LeaderPin", "Toast:Shifts",
        "Toast:ScanSyncEvery", "Toast:ScanSyncIdleSeconds", "Toast:AdminUsers", "Toast:TestWo",
        "LabelTemplateOptions:Types", "LabelTemplateOptions:Operations", "LabelTemplateOptions:Sizes", "ViindooProjects:Projects"
    ];

    public string FilePath => configuration["Toast:SettingsFile"] is { Length: > 0 } f
        ? Path.GetFullPath(Path.IsPathRooted(f) ? f : Path.Combine(env.ContentRootPath, f))
        : Path.Combine(env.ContentRootPath, "appsettings.json");

    // Giá trị trong file (thiếu thì mặc định của app). Không trả PIN / mật khẩu.
    public SettingsData Read()
    {
        var file = new ConfigurationBuilder().AddJsonFile(FilePath, optional: true, reloadOnChange: false).Build();
        var station = file.GetSection(StationOptions.Section).Get<StationOptions>() ?? new StationOptions();
        var users = file.GetSection(AdminUsersOptions.Section).Get<AdminUsersOptions>() ?? new AdminUsersOptions();
        return new SettingsData
        {
            Station = new StationSettings
            {
                PushProduction = station.PushMode,
                WriteDashboardLog = file.GetValue<bool>("Toast:WriteDashboardLog"),
                RequireLeaderPin = station.RequireLeaderPin,
                HasLeaderPin = !string.IsNullOrEmpty(station.LeaderPin),
                Shifts = station.Shifts,
                ScanSyncEvery = station.ScanSyncEvery,
                ScanSyncIdleSeconds = station.ScanSyncIdleSeconds
            },
            AdminUsers = users.AdminUsers.Select(u => new AdminUserSetting
            {
                UserName = u.UserName, OriginalUserName = u.UserName, HasPassword = !string.IsNullOrEmpty(u.Password)
            }).ToList(),
            LabelTemplate = file.GetSection(LabelTemplateOptions.Section).Get<LabelTemplateOptions>() ?? new LabelTemplateOptions(),
            Projects = (file.GetSection(ViindooProjectsOptions.Section).Get<ViindooProjectsOptions>() ?? new ViindooProjectsOptions()).Projects,
            TestWo = station.TestWo
        };
    }

    // Mục bị nguồn khác đè: key → mô tả nguồn đang thắng (kèm giá trị đang dùng với mục đơn, trừ PIN)
    public Dictionary<string, string> Overrides()
    {
        var result = new Dictionary<string, string>();
        if (configuration is not IConfigurationRoot root) return result;
        var providers = root.Providers.ToList();
        foreach (string key in Keys)
        {
            var winner = providers.LastOrDefault(p => p.TryGet(key, out _) || p.GetChildKeys([], key).Any());
            if (winner == null || IsSettingsFile(winner)) continue;
            string source = SourceName(winner);
            if (key != "Toast:LeaderPin" && winner.TryGet(key, out string? value)) source += $" (đang dùng: {value})";
            result[key] = source;
        }
        return result;
    }

    bool IsSettingsFile(IConfigurationProvider p) =>
        p is JsonConfigurationProvider json && json.Source.Path is { } path
        && json.Source.FileProvider?.GetFileInfo(path).PhysicalPath is { } physical
        && string.Equals(Path.GetFullPath(physical), FilePath, StringComparison.OrdinalIgnoreCase);

    static string SourceName(IConfigurationProvider p) => p switch
    {
        JsonConfigurationProvider json when json.Source.Path is { } path =>
            Path.GetFileName(path).Equals("secrets.json", StringComparison.OrdinalIgnoreCase) ? "user-secrets" : Path.GetFileName(path),
        EnvironmentVariablesConfigurationProvider => "biến môi trường",
        _ when p.GetType().Name.Contains("CommandLine") => "tham số dòng lệnh",
        _ => "cấu hình khác (" + p.GetType().Name.Replace("ConfigurationProvider", "") + ")"
    };

    // Kiểm tra + ghi file. currentUser = tài khoản đang đăng nhập (không được xoá). Trả lỗi (null = đã lưu) + danh sách mục đã đổi
    public async Task<(string? Error, List<string> Changed)> SaveAsync(SettingsData req, string? currentUser)
    {
        await WriteLock.WaitAsync();
        try
        {
            var root = File.Exists(FilePath)
                ? JsonNode.Parse(await File.ReadAllTextAsync(FilePath), documentOptions: ReadOptions) as JsonObject ?? new JsonObject()
                : new JsonObject();
            var toast = Child(root, "Toast");

            // ===== Trạm =====
            var s = req.Station ?? new StationSettings();
            if (s.ScanSyncEvery < 0 || s.ScanSyncIdleSeconds < 0)
                return ("Số pcs / số giây không được âm.", []);
            var shifts = ShiftRules.Normalize(s.Shifts);
            if (ShiftRules.Check(shifts).Errors is { Count: > 0 } shiftErrors) return ("Ca làm việc: " + string.Join(" ", shiftErrors), []);
            string? oldPin = Str(toast["LeaderPin"]);
            string? pin = string.IsNullOrWhiteSpace(s.LeaderPin) ? oldPin : s.LeaderPin.Trim();
            if (s.RequireLeaderPin && string.IsNullOrEmpty(pin)) return ("Bắt buộc PIN leader nhưng chưa có PIN.", []);

            // ===== Tài khoản admin =====
            var oldUsers = (toast["AdminUsers"] as JsonArray ?? [])
                .Select(n => (Name: Str(n?["UserName"]) ?? "", Password: Str(n?["Password"]) ?? ""))
                .ToList();
            var users = new JsonArray();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in req.AdminUsers ?? [])
            {
                string name = (u.UserName ?? "").Trim();
                if (name.Length == 0) return ("Tên đăng nhập admin không được trống.", []);
                if (!names.Add(name)) return ($"Tên đăng nhập \"{name}\" bị trùng.", []);
                string? password = string.IsNullOrEmpty(u.Password) ? null : u.Password;
                if (password == null && !string.IsNullOrEmpty(u.OriginalUserName))
                    password = oldUsers.FirstOrDefault(o => string.Equals(o.Name, u.OriginalUserName, StringComparison.OrdinalIgnoreCase)).Password;
                if (string.IsNullOrEmpty(password)) return ($"Tài khoản \"{name}\" chưa có mật khẩu.", []);
                users.Add(new JsonObject { ["UserName"] = name, ["Password"] = password });
            }
            if (users.Count == 0) return ("Phải còn ít nhất 1 tài khoản admin.", []);
            if (!string.IsNullOrEmpty(currentUser) && !names.Contains(currentUser))
                return ($"Không xoá / đổi tên được tài khoản đang đăng nhập ({currentUser}).", []);

            // ===== Mẫu tem =====
            var lt = req.LabelTemplate ?? new LabelTemplateOptions();
            var ltNode = Child(root, LabelTemplateOptions.Section);
            foreach (var (key, label, list) in new[] { ("Types", "Loại tem", lt.Types), ("Operations", "Công đoạn", lt.Operations), ("Sizes", "Khổ tem", lt.Sizes) })
            {
                var items = list ?? [];
                if (items.Count == 0) return ($"{label}: phải có ít nhất 1 giá trị.", []);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var o in items)
                {
                    o.Value = (o.Value ?? "").Trim();
                    o.Description = string.IsNullOrWhiteSpace(o.Description) ? null : o.Description.Trim();
                    if (o.Value.Length == 0) return ($"{label}: giá trị không được trống.", []);
                    if (!seen.Add(o.Value)) return ($"{label}: \"{o.Value}\" bị trùng.", []);
                }
                if (items.Count(o => o.IsDefault) > 1) return ($"{label}: chỉ được 1 giá trị mặc định.", []);
                ltNode[key] = new JsonArray(items.Select(o =>
                {
                    var n = new JsonObject { ["Value"] = o.Value };
                    if (o.Description != null) n["Description"] = o.Description;
                    if (o.IsDefault) n["IsDefault"] = true;
                    return (JsonNode)n;
                }).ToArray());
            }

            // ===== Dự án Viindoo =====
            var projectNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var projects = new JsonArray();
            foreach (var p in req.Projects ?? [])
            {
                string name = (p.Name ?? "").Trim();
                if (name.Length == 0) return ("Dự án Viindoo: tên dự án không được trống.", []);
                if (!projectNames.Add(name)) return ($"Dự án Viindoo: \"{name}\" bị trùng.", []);
                var n = new JsonObject { ["Name"] = name, ["Customer"] = (p.Customer ?? "").Trim() };
                if (!string.IsNullOrWhiteSpace(p.Note)) n["Note"] = p.Note.Trim();
                var sub = (p.SubTypes ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (sub.Count > 0) n["SubTypes"] = new JsonArray(sub.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
                projects.Add(n);
            }

            // ===== WO thử =====
            var wo = req.TestWo ?? new TestWoOptions();
            if (wo.ProductId < 0 || wo.ProductQty < 0) return ("WO thử: product id / số lượng không được âm.", []);

            // ===== Ghi =====
            var before = root.DeepClone();
            toast["PushProduction"] = PushModes.Parse(s.PushProduction);
            toast["WriteDashboardLog"] = s.WriteDashboardLog;
            toast["RequireLeaderPin"] = s.RequireLeaderPin;
            toast["LeaderPin"] = pin ?? "";
            // Bỏ tự kết thúc theo giờ không hoạt động (thay bằng chốt ca, 19/11/2026)
            toast.Remove("AutoEndInactiveHours");
            toast["Shifts"] = new JsonArray(shifts.Select(x =>
            {
                var n = new JsonObject { ["Name"] = x.Name, ["Start"] = x.Start, ["End"] = x.End };
                if (x.CloseAt != null) n["CloseAt"] = x.CloseAt;
                return (JsonNode)n;
            }).ToArray());
            toast["ScanSyncEvery"] = s.ScanSyncEvery;
            toast["ScanSyncIdleSeconds"] = s.ScanSyncIdleSeconds;
            toast["AdminUsers"] = users;
            var woNode = Child(toast, "TestWo");
            woNode["Name"] = (wo.Name ?? "").Trim();
            woNode["ProductId"] = wo.ProductId;
            woNode["ProductQty"] = wo.ProductQty;
            woNode["LotId"] = (wo.LotId ?? "").Trim();
            woNode["Po"] = (wo.Po ?? "").Trim();
            Child(root, ViindooProjectsOptions.Section)["Projects"] = projects;

            var changed = Changed(before, root);
            if (changed.Count == 0) return (null, changed);
            Backup();
            await File.WriteAllTextAsync(FilePath, root.ToJsonString(WriteOptions) + Environment.NewLine);
            return (null, changed);
        }
        finally
        {
            WriteLock.Release();
        }
    }

    // Mục đã đổi (để ghi log, không ghi giá trị PIN / mật khẩu)
    static List<string> Changed(JsonNode before, JsonNode after)
    {
        var list = new List<string>();
        foreach (string key in Keys)
        {
            var a = Find(before, key);
            var b = Find(after, key);
            if (!JsonNode.DeepEquals(a, b)) list.Add(key);
        }
        return list;
    }

    static JsonNode? Find(JsonNode root, string key)
    {
        JsonNode? n = root;
        foreach (string part in key.Split(':')) n = n?[part];
        return n;
    }

    // Giá trị chữ / số trong file (PIN có thể ghi dạng số 1234)
    static string? Str(JsonNode? n) => n is JsonValue v ? v.ToString() : null;

    static JsonObject Child(JsonObject parent, string name)
    {
        if (parent[name] is JsonObject o) return o;
        var created = new JsonObject();
        parent[name] = created;
        return created;
    }

    void Backup()
    {
        if (!File.Exists(FilePath)) return;
        string stamp = ToastClock.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        File.Copy(FilePath, $"{FilePath}.bak-{stamp}", overwrite: true);
        string dir = Path.GetDirectoryName(FilePath)!;
        foreach (string old in Directory.GetFiles(dir, Path.GetFileName(FilePath) + ".bak-*").OrderByDescending(f => f, StringComparer.Ordinal).Skip(KeepBackups))
        {
            try { File.Delete(old); }
            catch (IOException ex) { logger.LogWarning(ex, "Không xoá được bản sao lưu cũ {File}", old); }
        }
    }
}
