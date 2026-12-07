using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Toast.Web.Features.LabelTemplate;

// DPI của mẫu tem / máy in (người dùng chốt 20/11/2026): chỉ 300 và 600. Mẫu chuẩn 300 dpi, in trên máy 600 dpi thì Toast nhân đôi
// mọi toạ độ / kích thước trong ZPL lúc in (nhân 2 luôn ra số nguyên, không lệch). Mẫu 600 dpi in trên máy 300 dpi (21/11/2026): chia đôi,
// số lẻ làm tròn lên (nét / vạch barcode / độ phóng QR không nhỏ hơn mẫu, khác 0 thì tối thiểu 1), ảnh gộp 2×2 điểm (có 1 điểm đen là đen)
// -> gần đúng, nên in thử. Đổi trên ZPL mẫu (trước khi điền biến) để ^FXFIT căn barcode theo DPI máy in.
// Lệnh ZPL không biết cách đổi thì không đổi được (chặn in, báo tên lệnh) - mẫu tem phải "đạt chuẩn" mới vào phiên làm được.
public static class ZplDpi
{
    public const int Default = 300;
    public static readonly int[] Supported = [300, 600];

    public static bool IsSupported(int? dpi) => dpi is 300 or 600;

    // ^ hoặc ~ + 2 ký tự; tham số kéo đến lệnh kế tiếp (giống ZplLayout)
    static readonly Regex CommandRegex = new(@"[\^~]([A-Za-z@][A-Za-z0-9@])([^\^~]*)", RegexOptions.Singleline);

    // Lệnh có tham số là số điểm (dot): vị trí tham số cần nhân
    static readonly Dictionary<string, int[]> Scaled = new()
    {
        ["FO"] = [0, 1], ["FT"] = [0, 1], ["LH"] = [0, 1], ["PW"] = [0], ["LL"] = [0], ["LS"] = [0], ["LT"] = [0], ["TA"] = [0],
        ["GB"] = [0, 1, 2], ["GC"] = [0, 1], ["GD"] = [0, 1, 2], ["GE"] = [0, 1, 2],
        ["FB"] = [0, 2, 4], ["TB"] = [1, 2], ["CF"] = [1, 2], ["FP"] = [1],
        // ^BY rộng vạch, (tỉ lệ giữ nguyên), cao barcode
        ["BY"] = [0, 2],
        // Barcode: chiều cao (QR: độ phóng, Data Matrix: cỡ ô, PDF417: cao dòng)
        ["BC"] = [1], ["B3"] = [2], ["BA"] = [1], ["BE"] = [1], ["B8"] = [1], ["BU"] = [1], ["B9"] = [1], ["B2"] = [1],
        ["BQ"] = [2], ["BX"] = [1], ["B7"] = [1]
    };

    // Lệnh không có kích thước (dữ liệu, ký tự, cài đặt máy in): giữ nguyên
    static readonly HashSet<string> Neutral =
    [
        "XA", "XZ", "FS", "FD", "FV", "FH", "FX", "FR", "FN", "FW", "FC", "CI", "CW", "PQ", "PR", "MD", "SD", "JU", "LR", "MM", "MN", "MT",
        "PO", "PM", "JM", "PA", "JS", "XB",
        "CC", "CD", "CT" // đổi ký tự điều khiển (ZebraDesigner chèn `CT~~CD,~CC^~CT~` ở đầu file = trả về mặc định)
    ];

    // Đổi ZPL mẫu tem (chưa điền biến) từ DPI mẫu sang DPI máy in. Trả (ZPL, null) hoặc (null, lỗi)
    public static (string? zpl, string? error) Convert(string zpl, int fromDpi, int toDpi)
    {
        if (PairError(fromDpi, toDpi) is { } error) return (null, error);
        return fromDpi == toDpi ? (zpl, null) : Scale(zpl, up: toDpi > fromDpi);
    }

    // Mẫu DPI này in được trên máy DPI kia không (không xét nội dung ZPL). null = được
    public static string? PairError(int templateDpi, int printerDpi) =>
        IsSupported(templateDpi) && IsSupported(printerDpi)
            ? null
            : $"Chỉ hỗ trợ mẫu tem / máy in 300 hoặc 600 dpi (mẫu {templateDpi} dpi, máy in {printerDpi} dpi).";

    // Mẫu đạt chuẩn: 300 / 600 dpi và mọi lệnh đổi được sang DPI còn lại. null = đạt
    public static string? StandardError(LabelTemplate t)
    {
        if (!IsSupported(t.Dpi)) return $"Mẫu tem {t.Dpi} dpi: chỉ hỗ trợ 300 hoặc 600 dpi.";
        return Scale(t.ZplData, up: t.Dpi == 300).error;
    }

    // up: × 2 (300 -> 600). Xuống: ÷ 2 làm tròn lên (600 -> 300)
    static (string? zpl, string? error) Scale(string zpl, bool up)
    {
        var sb = new StringBuilder(zpl.Length + 64);
        var unsupported = new List<string>();
        int last = 0;
        foreach (Match m in CommandRegex.Matches(zpl))
        {
            string prefix = zpl[m.Index].ToString();
            string code = m.Groups[1].Value.ToUpperInvariant();
            string p = m.Groups[2].Value;
            sb.Append(zpl, last, m.Index - last);
            last = m.Index + m.Length;

            string? output = code switch
            {
                "GF" => ScaleGraphic(p, up, out string? gfError) is { } gf ? gf : Fail(gfError),
                "FX" => ScaleFitCell(p, up), // comment: chỉ đổi ô căn barcode ^FXFIT<trái>,<phải>
                _ when code[0] == 'A' => ScaleArgs(p, [1, 2], up), // font ^A0, ^AA..^AZ, ^A@: cao, rộng
                _ when Scaled.TryGetValue(code, out var idx) => ScaleArgs(p, idx, up),
                _ when Neutral.Contains(code) => p,
                _ => null
            };
            if (output == null)
            {
                if (!unsupported.Contains(prefix + code)) unsupported.Add(prefix + code);
                continue;
            }
            sb.Append(prefix).Append(m.Groups[1].Value).Append(output);
            // Giá trị mặc định của máy in tính theo điểm: barcode / chữ không có ^BY / ^CF trong mẫu cũng giữ đúng cỡ
            // (xuống: font A 9×5 là cỡ nhỏ nhất, không thu được)
            if (code == "XA") sb.Append(up ? "^BY4,3,20^CFA,18,10" : "^BY1,3,5");
        }
        sb.Append(zpl, last, zpl.Length - last);
        if (unsupported.Count > 0)
            return (null, $"Mẫu tem có lệnh ZPL chưa đổi DPI được: {string.Join(", ", unsupported)}.");
        return (sb.ToString(), null);

        string? Fail(string? error)
        {
            if (error != null && !unsupported.Contains(error)) unsupported.Add(error);
            return "";
        }
    }

    // Đổi các tham số số nguyên ở vị trí idx; trống / không phải số (VD mặc định, chữ N) giữ nguyên
    static string ScaleArgs(string p, int[] idx, bool up)
    {
        foreach (int i in idx)
        {
            string arg = ZplLayout.Arg(p, i);
            if (ZplLayout.TryInt(arg, out int v)) p = ZplLayout.ReplaceArg(p, i, Value(v, up).ToString(CultureInfo.InvariantCulture));
        }
        return p;
    }

    // ^FXFIT<trái>,<phải> (ô căn barcode ghi trong mẫu, VD CP_QTY tem POP) là toạ độ theo DPI mẫu: đổi cùng các toạ độ khác,
    // không thì máy 600 dpi căn barcode quanh tâm cũ (giữa tem thay vì cột phải). Comment khác giữ nguyên.
    static readonly Regex FitCellRegex = new(@"^(\s*FIT\s*)(\d+)(\s*,\s*)(\d+)", RegexOptions.IgnoreCase);

    static string ScaleFitCell(string p, bool up) => FitCellRegex.Replace(p, m =>
        m.Groups[1].Value + Value(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), up).ToString(CultureInfo.InvariantCulture)
        + m.Groups[3].Value + Value(int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture), up).ToString(CultureInfo.InvariantCulture), 1);

    // Xuống: chia đôi làm tròn ra xa 0 (3 -> 2, 1 -> 1, -3 -> -2): khác 0 thì vẫn khác 0, nét / vạch không mảnh hơn mẫu
    static int Value(int v, bool up) => up ? v * 2 : (int)Math.Round(v / 2.0, MidpointRounding.AwayFromZero);

    // ^GFa,b,c,d,data: ảnh đen trắng, d byte / dòng. Lên: mỗi điểm thành 2×2. Xuống: 2×2 điểm thành 1 (có điểm đen là đen). Ghi lại dạng :Z64:
    static string? ScaleGraphic(string p, bool up, out string? error)
    {
        error = null;
        var parts = p.Split(',', 5);
        if (parts.Length < 5 || !ZplLayout.TryInt(parts[2], out int total) || !ZplLayout.TryInt(parts[3], out int perRow) || total <= 0 || perRow <= 0)
        {
            error = "^GF (sai dạng)";
            return null;
        }
        if (!parts[0].Trim().Equals("A", StringComparison.OrdinalIgnoreCase))
        {
            error = "^GF dạng " + parts[0].Trim();
            return null;
        }
        string data = parts[4];
        string trailing = data[data.TrimEnd().Length..];
        byte[]? bytes = DecodeGraphic(data.Trim(), total, perRow);
        if (bytes == null)
        {
            error = "^GF (không đọc được ảnh)";
            return null;
        }

        int rows = total / perRow;
        byte[] output = up ? Enlarge(bytes, rows, perRow) : Shrink(bytes, rows, perRow);
        int newPerRow = up ? perRow * 2 : (perRow * 8 + 15) / 16;
        string encoded = EncodeZ64(output);
        return $"A,{output.Length},{output.Length},{newPerRow},{encoded}{trailing}";
    }

    static bool Black(byte[] bytes, int perRow, int r, int x) => (bytes[r * perRow + x / 8] & (0x80 >> (x % 8))) != 0;

    static void SetBlack(byte[] bytes, int perRow, int r, int x) => bytes[r * perRow + x / 8] |= (byte)(0x80 >> (x % 8));

    static byte[] Enlarge(byte[] bytes, int rows, int perRow)
    {
        int newPerRow = perRow * 2;
        var output = new byte[newPerRow * rows * 2];
        for (int r = 0; r < rows; r++)
            for (int x = 0; x < perRow * 8; x++)
                if (Black(bytes, perRow, r, x))
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++) SetBlack(output, newPerRow, 2 * r + dy, 2 * x + dx);
        return output;
    }

    static byte[] Shrink(byte[] bytes, int rows, int perRow)
    {
        int newPerRow = (perRow * 8 + 15) / 16, newRows = (rows + 1) / 2;
        var output = new byte[newPerRow * newRows];
        for (int r = 0; r < rows; r++)
            for (int x = 0; x < perRow * 8; x++)
                if (Black(bytes, perRow, r, x)) SetBlack(output, newPerRow, r / 2, x / 2);
        return output;
    }

    // Dữ liệu ảnh: :Z64:base64(zlib):CRC, :B64:base64:CRC, hoặc hex (có nén ký tự của ZPL: G..z lặp, ',' hết dòng là 0, '!' hết dòng là 1, ':' lặp dòng trước)
    public static byte[]? DecodeGraphic(string data, int total, int perRow)
    {
        try
        {
            byte[] bytes;
            if (data.StartsWith(":Z64:", StringComparison.OrdinalIgnoreCase) || data.StartsWith(":B64:", StringComparison.OrdinalIgnoreCase))
            {
                string body = data[5..];
                int end = body.IndexOf(':');
                byte[] raw = System.Convert.FromBase64String(end >= 0 ? body[..end] : body);
                if (char.ToUpperInvariant(data[1]) == 'Z')
                {
                    using var input = new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress);
                    using var ms = new MemoryStream();
                    input.CopyTo(ms);
                    bytes = ms.ToArray();
                }
                else bytes = raw;
            }
            else bytes = DecodeHex(data, perRow);
            if (bytes.Length < total) Array.Resize(ref bytes, total);
            return bytes;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException)
        {
            return null;
        }
    }

    static byte[] DecodeHex(string data, int perRow)
    {
        var nibbles = new List<byte>();
        var previous = new List<byte>();
        var current = new List<byte>();
        int repeat = 0;
        int rowNibbles = perRow * 2;

        void EndRow(byte fill)
        {
            while (current.Count < rowNibbles) current.Add(fill);
            nibbles.AddRange(current);
            previous = current;
            current = [];
        }

        foreach (char ch in data)
        {
            if (char.IsWhiteSpace(ch)) continue;
            if (ch is >= 'G' and <= 'Y') { repeat += ch - 'F'; continue; }
            if (ch is >= 'g' and <= 'z') { repeat += (ch - 'f') * 20; continue; }
            if (ch == ',') { EndRow(0); repeat = 0; continue; }
            if (ch == '!') { EndRow(0xF); repeat = 0; continue; }
            if (ch == ':') { current = [.. previous]; EndRow(0); repeat = 0; continue; }
            int v = System.Convert.ToInt32(ch.ToString(), 16);
            for (int i = 0; i < Math.Max(repeat, 1); i++)
            {
                current.Add((byte)v);
                if (current.Count == rowNibbles) EndRow(0);
            }
            repeat = 0;
        }
        if (current.Count > 0) EndRow(0);
        var bytes = new byte[nibbles.Count / 2];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)((nibbles[2 * i] << 4) | nibbles[2 * i + 1]);
        return bytes;
    }

    // :Z64: = zlib + base64 + CRC-16 (CCITT, khởi tạo 0) của chuỗi base64
    public static string EncodeZ64(byte[] bytes)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(bytes);
        string b64 = System.Convert.ToBase64String(ms.ToArray());
        return $":Z64:{b64}:{Crc16(Encoding.ASCII.GetBytes(b64)):X4}";
    }

    public static ushort Crc16(byte[] data)
    {
        ushort crc = 0;
        foreach (byte b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }
}
