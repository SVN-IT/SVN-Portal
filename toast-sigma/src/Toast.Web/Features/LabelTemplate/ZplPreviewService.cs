using System.Globalization;
using System.Text.RegularExpressions;
using BinaryKits.Zpl.Label.Elements;
using BinaryKits.Zpl.Viewer;
using BinaryKits.Zpl.Viewer.ElementDrawers;
using SkiaSharp;

namespace Toast.Web.Features.LabelTemplate;

// Vẽ ZPL thành ảnh PNG để xem trước (offline, thư viện BinaryKits.Zpl.Viewer).
// Chỉ là bản xem gần đúng: font và một số lệnh hiếm có thể khác máy in thật.
public static class ZplPreviewService
{
    // Kết quả JSON cho API xem trước (màn Mẫu tem, màn /toastv2): biến có giá trị được thay vào, biến trống giữ nguyên chữ {KEY}
    public static object PreviewResponse(ZplPreviewRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ZplData))
            return new { success = false, error = "Chưa có nội dung ZPL để xem." };

        string zpl = ZplVariables.Apply(req.ZplData, req.Variables);
        try
        {
            var result = Render(zpl, req.Size, req.Dpmm);
            if (result.TotalLabels == 0)
                return new { success = false, error = "Không tìm thấy tem nào có nội dung để vẽ (thiếu ^XA ... ^XZ hoặc ^FO/^FD?)." };
            return new
            {
                success = true,
                images = result.Images,
                totalLabels = result.TotalLabels,
                unsupportedCommands = result.UnsupportedCommands,
                widthMm = result.WidthMm,
                heightMm = result.HeightMm,
                dpmm = result.Dpmm,
                sizeSource = result.SizeSource,
                sizeWarning = result.SizeWarning,
                skippedElements = result.SkippedElements
            };
        }
        catch (Exception ex)
        {
            return new { success = false, error = "Không vẽ được mẫu tem: " + ex.Message };
        }
    }

    // Mật độ điểm (dots/mm) của máy Zebra: 12 = 300 dpi, 24 = 600 dpi (Toast chỉ dùng 2 loại này, ZplDpi)
    public static readonly int[] AllowedDpmm = { 12, 24 };
    public const int DefaultDpmm = 12; // 300 dpi
    // DPI lưu trong mẫu tem -> dots/mm
    public static readonly Dictionary<int, int> DpmmByDpi = new() { [300] = 12, [600] = 24 };
    const int MaxLabels = 20;         // 1 file ZPL có thể chứa nhiều tem (^XA..^XZ)
    const double DefaultWidthMm = 101.6, DefaultHeightMm = 152.4; // 4x6 inch
    const double MmPerInch = 25.4;
    const double MaxSideMm = 1016;    // 40 inch, chặn giá trị ^PW/^LL bất thường
    const double SizeToleranceInch = 0.1; // lệch dưới 0.1 inch coi như khớp Size

    // Lệnh cấu hình máy in, không ảnh hưởng hình tem nên không cần cảnh báo
    static readonly HashSet<string> IgnoredCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "^PW", "^LL", "^PQ", "^PR", "^MD", "^MN", "^MT", "^MM", "^JM", "^LS", "^LT", "~SD", "~TA", "^XB",
        "~CC", "~CD", "~CT" // đổi ký tự điều khiển, ZebraDesigner hay chèn ở đầu file
    };

    // Font nhúng trong app (thư mục Fonts), để máy nào cũng vẽ giống nhau, không phụ thuộc font của hệ điều hành
    // (máy không có font thì thư viện báo "Value cannot be null. (Parameter 'asset')").
    // ^A0 trên máy Zebra = CG Triumvirate Bold Condensed (bản quyền, không có file) -> TeX Gyre Heros Cn Bold (cùng kiểu Helvetica hẹp, đậm).
    // ^AA..^AH (font bitmap) -> DejaVu Sans Mono, giống mặc định của thư viện.
    public static readonly DrawerOptions DrawerOptions = CreateDrawerOptions();

    static DrawerOptions CreateDrawerOptions()
    {
        var options = new DrawerOptions();
        var fonts = options.FontManager;
        fonts.FontStack0.Insert(0, RegisterFont(fonts, "texgyreheroscn-bold.otf"));
        fonts.FontStackA.Insert(0, RegisterFont(fonts, "DejaVuSansMono.ttf"));
        var fallback = fonts.FontLoader;
        fonts.FontLoader = name => PrinterFontTypefaces.TryGetValue(name, out var typeface) ? typeface : fallback(name);
        return options;
    }

    // Font Toast nạp vào máy in (Printer/PrinterFonts, E:ARIAL.TTF…): thư viện chỉ truyền ký hiệu font vào FontLoader (^A@ nào cũng là "@",
    // không biết tên file), nên lúc vẽ đổi ^A@…E:ARIAL.TTF thành ký hiệu chữ thường riêng (^Aa, ^Ab: máy in thật không có font tên chữ thường)
    // rồi FontLoader trả đúng file đã nạp vào máy in (Arimo) → xem trước = bản in. Chỉ đổi lúc vẽ, ZPL lưu / gửi máy in giữ nguyên.
    // ^CW<c>,E:ARIAL.TTF (gán font cho ký hiệu c) thì ^A<c> / ^CF<c> cũng đổi theo.
    static readonly (Printer.PrinterFonts.Font Font, string Id)[] PrinterFontIds =
        Printer.PrinterFonts.All.Select((f, i) => (f, ((char)('a' + i)).ToString())).ToArray();

    static readonly Dictionary<string, SKTypeface> PrinterFontTypefaces = PrinterFontIds.ToDictionary(
        x => x.Id,
        x => SKTypeface.FromData(SKData.CreateCopy(Printer.PrinterFonts.Bytes(x.Font)))
            ?? throw new InvalidOperationException("Không đọc được font " + x.Font.Resource));

    // Tên file: E:ARIAL.TTF, ARIAL.TTF (không ổ), có / không .TTF; tên dài trước để ARIALBD không bị khớp thành ARIAL
    static readonly string PrinterFontNames = string.Join("|", PrinterFontIds.Select(x => x.Font.Key).OrderByDescending(k => k.Length));
    static readonly Regex PrinterFontA = new(@"\^A@([NRIB]?)((?:,[^,\^~]*){0,2}),\s*(?:[A-Z]:)?(" + PrinterFontNames + @")(?:\.TTF)?(?=[\^~\s]|$)", RegexOptions.IgnoreCase);
    static readonly Regex PrinterFontCw = new(@"\^CW([A-Z0-9]),\s*(?:[A-Z]:)?(" + PrinterFontNames + @")(?:\.TTF)?(?=[\^~\s]|$)", RegexOptions.IgnoreCase);

    static string FontId(string key) => PrinterFontIds.First(x => x.Font.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Id;

    // ITF (^B2) số chữ số lẻ (tính cả check digit e = Y): máy in Zebra tự thêm 0 ở đầu, thư viện xem trước thì bỏ cả barcode
    // → chỉ lúc vẽ, thêm 0 cho giống máy in (ZPL gửi máy in giữ nguyên). VD CP_QTY = 6 trên tem POP.
    public static string PadOddItf(string zpl)
    {
        if (zpl.IndexOf("^B2", StringComparison.OrdinalIgnoreCase) < 0) return zpl;
        var layout = ZplLayout.Parse(zpl);
        var sb = new System.Text.StringBuilder(zpl);
        foreach (var f in Enumerable.Reverse(layout.Fields))
        {
            var b2 = f.FirstOrDefault(c => c.Code == "B2");
            var fd = f.FirstOrDefault(c => c.Code == "FD");
            if (b2 == null || fd == null) continue;
            string digits = fd.Params.Trim();
            if (digits.Length == 0 || !digits.All(char.IsAsciiDigit)) continue;
            int n = digits.Length + (ZplLayout.Arg(b2.Params, 4).Equals("Y", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            if (n % 2 == 1) sb.Insert(fd.Start + 3 + (fd.Params.Length - fd.Params.TrimStart().Length), '0');
        }
        return sb.ToString();
    }

    // ^FPH,g (thêm g điểm giữa các ký tự, máy Zebra có, thư viện xem trước bỏ qua): chỉ lúc vẽ, chữ font máy in (^A@…E:ARIAL.TTF, hướng N, 1 dòng)
    // tách thành từng ký tự, ký tự sau cách ký tự trước = độ rộng ký tự (đo bằng đúng font Arimo như lúc vẽ) + g; có ^FB thì căn trái / giữa / phải
    // theo tổng độ rộng đã giãn. Field khác (font khác, xoay, nhiều dòng) giữ nguyên, ^FP vẫn báo lệnh chưa hỗ trợ. VD tem POP {P_NUMBER} / {DESC}.
    static readonly Regex FontKeyRegex = new(@",\s*(?:[A-Z]:)?(" + PrinterFontNames + @")(?:\.TTF)?\s*$", RegexOptions.IgnoreCase);

    public static string ApplyCharGap(string zpl)
    {
        if (zpl.IndexOf("^FP", StringComparison.OrdinalIgnoreCase) < 0) return zpl;
        var layout = ZplLayout.Parse(zpl);
        var sb = new System.Text.StringBuilder(zpl);
        foreach (var f in Enumerable.Reverse(layout.Fields))
        {
            var fp = f.FirstOrDefault(c => c.Code == "FP");
            var pos = ZplLayout.Position(f);
            var font = f.LastOrDefault(c => c.Code == "A@");
            var fd = f.FirstOrDefault(c => c.Code == "FD");
            var fs = f[^1];
            if (fp == null || pos == null || font == null || fd == null || fs.Code != "FS") continue;
            if (!ZplLayout.Arg(fp.Params, 0).Trim().Equals("H", StringComparison.OrdinalIgnoreCase)
                || !ZplLayout.TryInt(ZplLayout.Arg(fp.Params, 1), out int gap) || gap < 0) continue;
            var key = FontKeyRegex.Match(font.Params);
            string dir = ZplLayout.Arg(font.Params, 0).Trim();
            if (!key.Success || (dir.Length > 0 && !dir.Equals("N", StringComparison.OrdinalIgnoreCase))) continue;
            if (!ZplLayout.TryInt(ZplLayout.Arg(font.Params, 1), out int h) || h <= 0) continue;
            int w = ZplLayout.TryInt(ZplLayout.Arg(font.Params, 2), out int ww) && ww > 0 ? ww : h;
            if (!ZplLayout.TryInt(ZplLayout.Arg(pos.Params, 0), out int x) || !ZplLayout.TryInt(ZplLayout.Arg(pos.Params, 1), out int y)) continue;

            var fb = f.FirstOrDefault(c => c.Code == "FB");
            char? esc = ZplNormalizer.Escape(f);
            bool utf8 = f.Any(c => c.Code == "CI" && c.Start < fd.Start && ZplLayout.Arg(c.Params, 0).Trim() == "28");
            string text = ZplNormalizer.Decode(fb != null ? ZplNormalizer.StripLineBreak(fd.Params, esc) : fd.Params, esc, fb != null, utf8);
            if (text.Length == 0 || text.Contains('\n') || (fb != null && text.Contains("\\&"))) continue;

            // Vị trí ký tự đo bằng HarfBuzz (SKShaper) như thư viện vẽ (có kerning: "STRAP, PC, PINK" hẹp hơn cộng từng chữ ~8 điểm)
            var typeface = PrinterFontTypefaces[FontId(key.Groups[1].Value)];
            using var skFont = new SKFont(typeface, h) { ScaleX = (float)w / h };
            using var shaper = new SkiaSharp.HarfBuzz.SKShaper(typeface);
            var shaped = shaper.Shape(text, skFont);
            var startX = new Dictionary<int, float>();
            for (int i = 0; i < shaped.Clusters.Length; i++)
            {
                int cluster = (int)shaped.Clusters[i];
                float px = shaped.Points[i].X;
                startX[cluster] = startX.TryGetValue(cluster, out float old) ? Math.Min(old, px) : px;
            }
            var parts = new List<(string Ch, float X)>();
            var chars = System.Globalization.StringInfo.GetTextElementEnumerator(text);
            while (chars.MoveNext())
            {
                int at = System.Text.Encoding.UTF8.GetByteCount(text.AsSpan(0, chars.ElementIndex)); // cluster của SKShaper = vị trí byte UTF-8
                float px = startX.TryGetValue(at, out float sx) ? sx : parts.Count > 0 ? parts[^1].X : 0;
                parts.Add(((string)chars.Current, px + gap * parts.Count));
            }
            // Căn ^FB: thư viện lấy độ rộng = mép trái + mép phải vùng mực của chữ (MeasureText bounds, không kerning) → làm y vậy để ^FPH,0
            // ra đúng như không có ^FP
            skFont.MeasureText(text, out SKRect ink);
            float total = ink.Left + ink.Right + gap * (parts.Count - 1);
            float left = x;
            if (fb != null && ZplLayout.TryInt(ZplLayout.Arg(fb.Params, 0), out int box) && box > 0)
            {
                string align = ZplLayout.Arg(fb.Params, 3).Trim().ToUpperInvariant();
                left += align switch { "C" => (box - total) / 2, "R" => box - total, _ => 0 };
            }

            // Từng ký tự: giữ lệnh font / bảng mã của field; ^ ~ \ ghi dạng mã ^FH, ký tự khác ghi thẳng (chuỗi đã giải mã)
            string ci = string.Concat(f.Where(c => c.Code == "CI" && c.Start > pos.Start && c.Start < fd.Start).Select(c => zpl.Substring(c.Start, c.Length)));
            string fontCmd = zpl.Substring(font.Start, font.Length);
            var outSb = new System.Text.StringBuilder();
            foreach (var (ch, px) in parts)
            {
                string data = ch switch { "^" => "\\5E", "~" => "\\7E", "\\" => "\\5C", _ => ch };
                outSb.Append('^').Append(pos.Code).Append((int)Math.Round(left + px)).Append(',').Append(y)
                    .Append(fontCmd).Append(ci).Append("^FH\\^FD").Append(data).Append("^FS");
            }
            sb.Remove(pos.Start, fs.Start + fs.Length - pos.Start).Insert(pos.Start, outSb.ToString());
        }
        return sb.ToString();
    }

    public static string UsePrinterFonts(string zpl)
    {
        if (zpl.IndexOf("ARIAL", StringComparison.OrdinalIgnoreCase) < 0) return zpl;
        // ^CW trước, phân biệt hoa / thường: ký hiệu font thật là chữ hoa / số, không đụng ^Aa / ^Ab vừa tạo
        var mapped = new Dictionary<char, string>();
        zpl = PrinterFontCw.Replace(zpl, m => { mapped[char.ToUpperInvariant(m.Groups[1].Value[0])] = FontId(m.Groups[2].Value); return ""; });
        foreach (var (c, id) in mapped)
            zpl = Regex.Replace(zpl, @"\^(A|CF)" + Regex.Escape(c.ToString()) + "(?=[NRIB,\\^~\\s]|$)", m => "^" + m.Groups[1].Value + id);
        return PrinterFontA.Replace(zpl, m => "^A" + FontId(m.Groups[3].Value) + m.Groups[1].Value + m.Groups[2].Value);
    }

    static string RegisterFont(FontManager fonts, string file)
    {
        using var stream = typeof(ZplPreviewService).Assembly.GetManifestResourceStream("Toast.Fonts." + file)
            ?? throw new InvalidOperationException("Thiếu font nhúng " + file);
        var typeface = SKTypeface.FromStream(stream)
            ?? throw new InvalidOperationException("Không đọc được font nhúng " + file);
        fonts.RegisterTypeface(typeface);
        return typeface.FamilyName;
    }

    // Chỉ báo các mục đúng dạng lệnh ZPL (^XX / ~XX), bỏ mảnh vụn như "CT", "^" do parser tách ra
    static readonly Regex CommandRegex = new(@"^[\^~][A-Za-z0-9]{2}$");

    static readonly Regex SizeRegex = new(@"^\s*(\d+(?:\.\d+)?)\s*x\s*(\d+(?:\.\d+)?)\s*$", RegexOptions.IgnoreCase);
    // Khổ tem máy in thật dùng: ^PW = rộng, ^LL = dài (đơn vị điểm)
    static readonly Regex PrintWidthRegex = new(@"\^PW(\d+)", RegexOptions.IgnoreCase);
    static readonly Regex LabelLengthRegex = new(@"\^LL(\d+)", RegexOptions.IgnoreCase);

    public class Result
    {
        public List<string> Images { get; set; } = new();          // PNG base64
        public List<string> UnsupportedCommands { get; set; } = new();
        public int TotalLabels { get; set; }
        public double WidthMm { get; set; }
        public double HeightMm { get; set; }
        public int Dpmm { get; set; }
        // Mô tả khổ tem lấy từ đâu (ZPL hay cột Size)
        public string SizeSource { get; set; } = "";
        // Cảnh báo khi khổ trong ZPL khác Size đang chọn
        public string? SizeWarning { get; set; }
        // Phần tử không vẽ được (VD: mã vạch chứa ký tự không hợp lệ, biến {KEY} chưa điền) nên bị bỏ qua
        public List<string> SkippedElements { get; set; } = new();
    }

    // size dạng "4x6" (inch). dpmm ngoài danh sách cho phép thì dùng 300 dpi.
    // Khổ tem: ưu tiên ^PW/^LL trong ZPL (giống máy in), thiếu thì lấy theo size, size không đọc được thì 4x6.
    public static Result Render(string zpl, string? size, int? dpmm)
    {
        int density = dpmm.HasValue && AllowedDpmm.Contains(dpmm.Value) ? dpmm.Value : DefaultDpmm;
        var sizeMm = ParseSizeMm(size);
        int? pwDots = LastDots(PrintWidthRegex, zpl);
        int? llDots = LastDots(LabelLengthRegex, zpl);

        double widthMm = DotsToMm(pwDots, density) ?? sizeMm?.widthMm ?? DefaultWidthMm;
        double heightMm = DotsToMm(llDots, density) ?? sizeMm?.heightMm ?? DefaultHeightMm;

        IPrinterStorage storage = new PrinterStorage();
        var analyzer = new ZplAnalyzer(storage);
        var drawer = new ZplElementDrawer(storage, DrawerOptions);
        var info = analyzer.Analyze(PadOddItf(UsePrinterFonts(ApplyCharGap(zpl))));

        // File xuất từ ZebraDesigner/BarTender thường có 1 khối ^XA..^XZ chỉ chứa lệnh cấu hình máy in
        // (~JS, ^PO, ^JU, ^CI...). Máy in không in ra gì cho khối đó nên bỏ qua, chỉ giữ tem có phần tử để vẽ.
        var labels = info.LabelInfos
            .Where(l => l.ZplElements.Any(e => e is ZplPositionedElementBase))
            .ToList();

        var result = new Result
        {
            TotalLabels = labels.Count,
            WidthMm = widthMm,
            HeightMm = heightMm,
            Dpmm = density,
            SizeSource = DescribeSource(pwDots, llDots, sizeMm != null ? size!.Trim() : null),
            SizeWarning = BuildSizeWarning(pwDots, llDots, density, size, sizeMm),
            UnsupportedCommands = (info.UnknownCommands ?? Array.Empty<string>())
                .Select(c => c.Length > 3 ? c.Substring(0, 3) : c)
                .Where(c => CommandRegex.IsMatch(c) && !IgnoredCommands.Contains(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
        };

        foreach (var label in labels.Take(MaxLabels))
        {
            byte[] png;
            try
            {
                png = drawer.Draw(label.ZplElements, widthMm, heightMm, density);
            }
            catch
            {
                // 1 phần tử lỗi làm hỏng cả tem: vẽ thử từng phần tử, bỏ phần tử lỗi rồi vẽ lại phần còn lại
                var drawable = SkipBrokenElements(drawer, label.ZplElements, result.SkippedElements);
                if (drawable.Count == 0) throw;
                png = drawer.Draw(drawable, widthMm, heightMm, density);
            }
            result.Images.Add(Convert.ToBase64String(png));
        }
        return result;
    }

    // Vẽ thử từng phần tử trên khổ nhỏ, mật độ thấp (chỉ để kiểm tra lỗi, nhanh), trả về các phần tử vẽ được
    static List<ZplElementBase> SkipBrokenElements(ZplElementDrawer drawer, IEnumerable<ZplElementBase> elements, List<string> skipped)
    {
        const double ProbeSizeMm = 25.4;
        const int ProbeDpmm = 6;
        var ok = new List<ZplElementBase>();
        foreach (var element in elements)
        {
            try
            {
                drawer.Draw(new[] { element }, ProbeSizeMm, ProbeSizeMm, ProbeDpmm);
                ok.Add(element);
            }
            catch (Exception ex)
            {
                if (!skipped.Contains(ex.Message)) skipped.Add(ex.Message);
            }
        }
        return ok;
    }

    // Lấy giá trị cuối cùng (khối tem thật thường nằm sau khối cấu hình)
    static int? LastDots(Regex regex, string zpl)
    {
        var matches = regex.Matches(zpl);
        for (int i = matches.Count - 1; i >= 0; i--)
        {
            if (int.TryParse(matches[i].Groups[1].Value, out int dots) && dots > 0)
                return dots;
        }
        return null;
    }

    static double? DotsToMm(int? dots, int dpmm)
    {
        if (!dots.HasValue) return null;
        double mm = (double)dots.Value / dpmm;
        return mm <= MaxSideMm ? mm : null;
    }

    static string DescribeSource(int? pwDots, int? llDots, string? size)
    {
        if (pwDots.HasValue && llDots.HasValue) return $"theo ZPL (^PW{pwDots} ^LL{llDots})";
        if (pwDots.HasValue) return $"rộng theo ZPL (^PW{pwDots}), dài theo Size {size ?? "4x6"}";
        if (llDots.HasValue) return $"dài theo ZPL (^LL{llDots}), rộng theo Size {size ?? "4x6"}";
        return size != null ? $"theo Size {size}" : "mặc định 4x6 (chưa chọn Size)";
    }

    // Cảnh báo khi ZPL khai báo đủ ^PW + ^LL mà khác Size đang chọn. Gợi ý DPI khác nếu với DPI đó thì khớp Size.
    static string? BuildSizeWarning(int? pwDots, int? llDots, int density, string? size, (double widthMm, double heightMm)? sizeMm)
    {
        if (!pwDots.HasValue || !llDots.HasValue || sizeMm == null) return null;
        if (Matches(pwDots.Value, llDots.Value, density, sizeMm.Value)) return null;

        string msg = $"ZPL khai báo khổ {Inch(pwDots.Value, density)} × {Inch(llDots.Value, density)} inch ở {Dpi(density)}, " +
                     $"khác Size đang chọn {size!.Trim()}.";

        var otherDpmm = AllowedDpmm.Where(d => d != density && Matches(pwDots.Value, llDots.Value, d, sizeMm.Value)).ToList();
        if (otherDpmm.Count > 0)
            msg += $" Nếu mẫu này dành cho máy {string.Join(" / ", otherDpmm.Select(Dpi))} thì khổ khớp với Size.";
        else
            msg += " Kiểm tra lại Size của mẫu tem hoặc DPI của máy in.";
        return msg;
    }

    // So khớp theo inch với DPI danh nghĩa (600/300) - phần mềm thiết kế tem tính ^PW/^LL theo con số này
    static bool Matches(int pwDots, int llDots, int dpmm, (double widthMm, double heightMm) size) =>
        Math.Abs(DotsToInch(pwDots, dpmm) - size.widthMm / MmPerInch) <= SizeToleranceInch
        && Math.Abs(DotsToInch(llDots, dpmm) - size.heightMm / MmPerInch) <= SizeToleranceInch;

    static double DotsToInch(int dots, int dpmm) => dots / (double)NominalDpi(dpmm);

    static string Inch(int dots, int dpmm) =>
        Math.Round(DotsToInch(dots, dpmm), 2).ToString("0.##", CultureInfo.InvariantCulture);

    // Máy "600 dpi" thực tế là 24 dots/mm (609.6 dpi), nhưng tài liệu và phần mềm thiết kế đều gọi theo số danh nghĩa
    static int NominalDpi(int dpmm) => dpmm switch
    {
        12 => 300,
        24 => 600,
        _ => (int)Math.Round(dpmm * MmPerInch)
    };

    static string Dpi(int dpmm) => NominalDpi(dpmm) + " dpi";

    static (double widthMm, double heightMm)? ParseSizeMm(string? size)
    {
        var m = SizeRegex.Match(size ?? "");
        if (m.Success
            && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double w)
            && double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double h)
            && w > 0 && h > 0 && w <= 20 && h <= 40)
        {
            return (w * MmPerInch, h * MmPerInch);
        }
        return null;
    }
}
