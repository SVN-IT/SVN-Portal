using System.Text.RegularExpressions;

namespace Toast.Web.Features.LabelTemplate;

/// <summary>
/// In n bản bằng 1 format + <c>^PQ n</c> (máy in tự đếm, <c>~HS</c> đọc được số tem còn lại) thay vì gửi lặp ZPL n lần. Dùng cho POP (02/12/2026).
/// Sửa format cuối (từ ^XA cuối tới ^XZ của nó; khối cài đặt đầu file ZebraDesigner giữ nguyên): bỏ ^PQ có sẵn, thêm ^PQn,0,1,Y trước ^XZ.
/// Cùng cách làm ở pop.js (setQuantity) cho lúc in khi mất kết nối.
/// </summary>
public static partial class ZplQuantity
{
    [GeneratedRegex(@"\^PQ[^\^~]*", RegexOptions.IgnoreCase)]
    private static partial Regex PqRegex();

    public static string Set(string zpl, int copies)
    {
        int start = zpl.LastIndexOf("^XA", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return zpl;
        int end = zpl.IndexOf("^XZ", start, StringComparison.OrdinalIgnoreCase);
        string body = end < 0 ? zpl[start..] : zpl[start..end];
        body = PqRegex().Replace(body, "") + $"^PQ{Math.Max(copies, 1)},0,1,Y";
        return zpl[..start] + body + (end < 0 ? "^XZ" : zpl[end..]);
    }
}
