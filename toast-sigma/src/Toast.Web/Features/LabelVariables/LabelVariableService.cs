using Toast.Web.Data;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Toast.Web.Features.LabelPrint;
using Toast.Web.Features.LabelTemplate;

namespace Toast.Web.Features.LabelVariables;

// Màn Biến tem: đọc / ghi Configs/label-variables.json (file app nạp với reloadOnChange, sửa là nhận).
// Ghi lại cả file (comment cũ mất, đầu file có comment cố định); trước khi ghi sao lưu .bak-yyyyMMdd-HHmmss, giữ 5 bản.
// Biến xác định bằng (Dự án, Key); biến đang Khoá không sửa / xoá được.
public sealed partial class LabelVariableService(IConfiguration configuration, IWebHostEnvironment env,
    IOptionsMonitor<LabelTemplateOptions> templateOptions)
{
    public const string DefaultFile = "Configs/label-variables.json";
    const int KeepBackups = 5;
    static readonly SemaphoreSlim WriteLock = new(1, 1);
    static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, PropertyNameCaseInsensitive = true
    };
    static readonly JsonSerializerOptions LineOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // giữ chữ tiếng Việt dễ đọc
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault
    };

    [GeneratedRegex("^[A-Z0-9_]+$")]
    private static partial Regex KeyRegex();

    // Toast:LabelVariablesFile đổi file (chỉ để test)
    public string FilePath => configuration["Toast:LabelVariablesFile"] is { Length: > 0 } f
        ? Path.GetFullPath(Path.IsPathRooted(f) ? f : Path.Combine(env.ContentRootPath, f))
        : Path.Combine(env.ContentRootPath, DefaultFile);

    // Dự án chọn được = Công đoạn của mẫu tem
    public List<string> Projects() => templateOptions.CurrentValue.Operations.Select(o => o.Value).Where(v => v.Length > 0).ToList();

    public List<LabelVariableDefinition> Read()
    {
        if (!File.Exists(FilePath)) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(FilePath),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!doc.RootElement.TryGetProperty(LabelVariablesOptions.Section, out var section)
            || !section.TryGetProperty(nameof(LabelVariablesOptions.Variables), out var list)
            || list.ValueKind != JsonValueKind.Array)
            return [];
        return list.Deserialize<List<LabelVariableDefinition>>(ReadOptions) ?? [];
    }

    // Thêm (original = null) hoặc sửa biến (original = Dự án + Key trước khi sửa). Trả lỗi, null = đã lưu.
    public async Task<string?> SaveAsync(VariableRef? original, LabelVariableDefinition input)
    {
        var v = Clean(input);
        string? error = Validate(v);
        if (error != null) return error;
        if (v.Project != null) v.Project = Projects().First(p => string.Equals(p, v.Project, StringComparison.OrdinalIgnoreCase));

        await WriteLock.WaitAsync();
        try
        {
            var list = Read();
            int index = -1;
            if (original != null)
            {
                index = list.FindIndex(x => original.Matches(x));
                if (index < 0) return "Biến không còn trong file (có thể vừa bị sửa / xoá). Tải lại trang.";
                if (list[index].Locked) return $"Biến {{{list[index].Key}}} đang khoá. Mở khoá trước khi sửa.";
                v.Locked = list[index].Locked;
            }
            if (list.Where((x, i) => i != index).Any(x => new VariableRef(x.Project, x.Key).Matches(v)))
                return $"Đã có biến {{{v.Key}}} " + (LabelVariableResolver.IsShared(v) ? "dùng chung." : $"của dự án {v.Project}.");

            if (index >= 0) list[index] = v; else list.Add(v);
            await WriteAsync(list);
            return null;
        }
        finally { WriteLock.Release(); }
    }

    public async Task<string?> DeleteAsync(VariableRef target)
    {
        await WriteLock.WaitAsync();
        try
        {
            var list = Read();
            int index = list.FindIndex(target.Matches);
            if (index < 0) return "Biến không còn trong file (có thể vừa bị sửa / xoá). Tải lại trang.";
            if (list[index].Locked) return $"Biến {{{list[index].Key}}} đang khoá. Mở khoá trước khi xoá.";
            list.RemoveAt(index);
            await WriteAsync(list);
            return null;
        }
        finally { WriteLock.Release(); }
    }

    public async Task<string?> SetLockedAsync(VariableRef target, bool locked)
    {
        await WriteLock.WaitAsync();
        try
        {
            var list = Read();
            int index = list.FindIndex(target.Matches);
            if (index < 0) return "Biến không còn trong file (có thể vừa bị sửa / xoá). Tải lại trang.";
            if (list[index].Locked == locked) return null;
            list[index].Locked = locked;
            await WriteAsync(list);
            return null;
        }
        finally { WriteLock.Release(); }
    }

    static LabelVariableDefinition Clean(LabelVariableDefinition v)
    {
        string source = (v.Source ?? "").Trim().ToLowerInvariant();
        bool dateTime = source == "system" && v.Field?.Trim() == "now";
        return new LabelVariableDefinition
        {
            Key = (v.Key ?? "").Trim().ToUpperInvariant(),
            Label = (v.Label ?? "").Trim(),
            Project = string.IsNullOrWhiteSpace(v.Project) ? null : v.Project.Trim(),
            Source = source,
            Field = source == LabelVariableResolver.SourceManual || string.IsNullOrWhiteSpace(v.Field) ? null : v.Field.Trim(),
            Format = dateTime && !string.IsNullOrWhiteSpace(v.Format) ? v.Format.Trim() : null,
            Optional = v.Optional
        };
    }

    string? Validate(LabelVariableDefinition v)
    {
        if (v.Key.Length == 0) return "Chưa nhập tên biến.";
        if (!KeyRegex().IsMatch(v.Key)) return "Tên biến chỉ gồm chữ A-Z, số và dấu _ (VD LOT_ID).";
        if (v.Project != null && !Projects().Contains(v.Project, StringComparer.OrdinalIgnoreCase))
            return $"Dự án \"{v.Project}\" không có trong danh sách Công đoạn của mẫu tem.";
        var source = LabelVariableResolver.Sources.FirstOrDefault(s => s.Key == v.Source);
        if (source == null) return "Chưa chọn nguồn.";
        if (source.Fields.Count > 0 && !source.Fields.Any(f => f.Key == v.Field)) return "Chưa chọn trường của nguồn " + source.Label + ".";
        if (v.Format != null)
        {
            try { _ = ToastClock.Now.ToString(v.Format, CultureInfo.InvariantCulture); }
            catch (FormatException) { return "Định dạng ngày giờ không hợp lệ."; }
        }
        return null;
    }

    async Task WriteAsync(List<LabelVariableDefinition> list)
    {
        var sb = new StringBuilder();
        sb.AppendLine("{");
        sb.AppendLine("  // Biến {KEY} trong mẫu tem ZPL tự lấy giá trị từ đâu. Sửa ở màn Biến tem (/admin/label-variable), màn ghi lại cả file.");
        sb.AppendLine("  // Project: trống = dùng chung, có = chỉ cho mẫu tem có Công đoạn đó (thắng biến dùng chung cùng tên).");
        sb.AppendLine("  // Source / Field: danh sách ở LabelVariableResolver.Sources. Optional: true = được để trống. Locked: true = khoá sửa / xoá.");
        sb.AppendLine("  // Giá trị lưu trong mẫu tem (màn Mẫu tem) luôn thắng giá trị tự lấy ở đây. Sửa file này không cần khởi động lại app.");
        sb.AppendLine($"  \"{LabelVariablesOptions.Section}\": {{");
        sb.AppendLine($"    \"{nameof(LabelVariablesOptions.Variables)}\": [");
        for (int i = 0; i < list.Count; i++)
            sb.Append("      ").Append(JsonSerializer.Serialize(list[i], LineOptions)).AppendLine(i < list.Count - 1 ? "," : "");
        sb.AppendLine("    ]");
        sb.AppendLine("  }");
        sb.AppendLine("}");

        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        Backup();
        await File.WriteAllTextAsync(FilePath, sb.ToString());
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
            catch (IOException) { }
        }
    }
}

// Biến xác định bằng Dự án (trống = dùng chung) + Key, không phân biệt hoa thường
public sealed record VariableRef(string? Project, string Key)
{
    public bool Matches(LabelVariableDefinition v) =>
        string.Equals(v.Key.Trim(), Key.Trim(), StringComparison.OrdinalIgnoreCase)
        && string.Equals((v.Project ?? "").Trim(), (Project ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
}
