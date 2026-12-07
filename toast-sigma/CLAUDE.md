# CLAUDE.md

Hướng dẫn cho Claude Code khi làm việc trong repo Toast. Trả lời người dùng bằng tiếng Việt.

## Dự án

Toast thay thế Twist (trong SVN-Portal): quét barcode pcs → đủ số lượng in tem box → đủ box in tem carton
(hoặc plate, tuỳ dự án), nhập kết quả sản xuất với Viindoo, chọn máy in, in tự động / in tay, màn quản trị.
Làm cho đơn hàng Toast nhưng hướng tới dùng chung nhiều dự án.

Hiện tại repo là **boilerplate** (xem README.md). Người dùng thiết kế và làm lại **từng bước thủ công**.
Bản thử nghiệm cũ ở `~/work/Toast-backup-20261030`: chỉ để tham khảo, không khôi phục.

## Quy tắc làm việc (bắt buộc)

- **Bàn trước, làm sau.** Đề xuất bước nhỏ, chờ người dùng đồng ý rồi mới code. Không tự thêm tính năng,
  bảng, project hay lớp trừu tượng ngoài yêu cầu. Bản cũ bị bỏ vì over-engineer (16 bảng, 5 project).
- Câu hỏi "làm thế nào" → hướng dẫn bằng công cụ đang có, không tự tạo file cấu hình mới.
- **Không kết nối DB, không chạy SQL** dưới bất kỳ hình thức nào. Chỉ viết file `.sql` vào `db/scripts/`
  để người dùng tự chạy trong DBeaver.
- **Không ghi gì lên Viindoo** (write, create, button_mark_done…) trong lúc phát triển/test.
  Chỉ được đọc (search_read, read, fields_get) khi người dùng cho phép, và mọi query phải có `limit`.
- Không chạy app SVN-Portal (nó query DB production lúc khởi động).
- Không commit mật khẩu / chuỗi kết nối thật. Trên server chúng nằm trong `appsettings.Production.json`
  (đã gitignore). Mật khẩu admin dạng chữ thường trong config, giống TwistAdmin (người dùng đã chọn).
- Commit chỉ khi người dùng yêu cầu.

## Kỹ thuật

- ASP.NET Core 8 MVC, 1 project `src/Toast.Web` + 1 project test `tests/Toast.Tests` (xUnit).
- **Chia thư mục theo chức năng**: mỗi chức năng là `src/Toast.Web/Features/<Tên>/` chứa controller, view
  `.cshtml` và service của nó (namespace `Toast.Web.Features.<Tên>`). Không tạo lại `Controllers/`, `Views/`,
  `Areas/`. Layout/partial dùng chung ở `Shared/`. Chỗ tìm view cấu hình trong `Program.cs`.
- **Đường dẫn**: `/` chuyển sang `/toast` = màn công nhân (quét, in tự động, không cần đăng nhập admin).
  `/admin/...` = quản trị (đăng nhập). Controller dùng attribute route `[Route("admin/<tên>")]`.
  (Đổi từ `/toast/admin` sang `/admin` 01/12/2026, người dùng chốt: Toast dùng chung nhiều dự án. Đường cũ `/toast/admin/...` tự chuyển sang `/admin/...`
  bằng middleware trong `Program.cs` (307, giữ query + phương thức), để bookmark / trang cũ còn mở vẫn dùng được. Màn trạm `/toast` giữ nguyên.)
- Giao diện **Vuexy** (`wwwroot/themes/vuexy`, giống SVN-Portal TwistAdmin). Menu ở biến `menuItems`
  trong `Shared/_Layout.cshtml`.
- EF Core + SQL Server. Bảng nằm trong `svn_pentaho.dbo`, tên tự có tiền tố `Toast_`
  (cấu hình trong `Data/ToastDbContext.cs`). Giữ số bảng tối thiểu.
- Máy dev chạy SQLite (`toast-dev.db`, khai báo `ConnectionStrings:ToastSqlite` trong appsettings.json; không dùng appsettings.Development.json (bỏ 17/11/2026, người dùng chỉ dùng appsettings.json),
  bảng tự tạo bằng EnsureCreated; `Data/DevSqlite.cs` khi cấu trúc bảng đổi: sao lưu file cũ thành `toast-dev.db.bak-<thời gian>`, tạo lại và chép
  dữ liệu cũ sang (bảng / cột còn tồn tại), giữ 5 bản sao lưu). Test dùng `ToastFactory` với file SQLite tạm. Migration luôn sinh cho SQL Server
  nhờ `Data/DesignTimeDbContextFactory.cs`.
- Xem trước tem (`ZplPreviewService`, BinaryKits.Zpl.Viewer / SkiaSharp) dùng **font nhúng** `Features/LabelTemplate/Fonts` (EmbeddedResource):
  `^A0` → TeX Gyre Heros Cn Bold (thay CG Triumvirate Bold Condensed của Zebra, bản quyền), `^AA`..`^AH` → DejaVu Sans Mono. Không phụ thuộc font
  hệ điều hành (máy không có font từng báo `Value cannot be null. (Parameter 'asset')`).
- **Căn barcode `^FXFIT`** (13/11/2026, `Features/LabelTemplate/ZplBarcodeFit.cs`, chạy cuối `ZplVariables.Apply` nên xem trước = in): barcode Code 128
  hướng N có comment `^FXFIT` (trong field hoặc field ngay trước, máy in bỏ qua `^FX`) → sau khi điền biến: mã hoá ngắn nhất (`>:`/`>;`/`>5`/`>6`),
  căn giữa ô khung (đường `^GB` dọc bao quanh, không có thì 0 / `^PW`), không vừa (kể cả lề 10 module) thì giảm `^BY`. Không đánh dấu = ZPL giữ nguyên
  (người dùng chốt: Toast chỉ sửa ZPL khi mẫu tự đánh dấu). Bỏ qua khi còn biến chưa điền, mode ≠ N, có ký tự thoát `^FH`, đã có `>` giữa dữ liệu.
  **ITF `^B2` / UPC-A `^BU`** (27/11/2026, người dùng yêu cầu): `^FXFIT` căn giữa cả 2 loại (không đổi dữ liệu, phải toàn số, UPC-A ≤ 12 số). Độ rộng đo bằng bộ
  xem trước (vạch bắt đầu đúng x của `^FT`): ITF = 6n + N + số chữ số × (3n + 2N) (n = `^BY`, N = n × tỉ lệ làm tròn; số lẻ +1, check digit `e = Y` +1),
  UPC-A = 95 × n (số dưới thò ra 2 bên đều nhau); lề ITF 10 / UPC-A 9 module. EAN-13 `^BE` chưa làm. Không có đường kẻ thì ô = cả tem: barcode ở cột
  phải (VD CP_QTY tem case) tick căn giữa sẽ ra giữa tem. **Ô ghi trong mẫu** `^FXFIT<trái>,<phải>` (01/12/2026, người dùng chốt; tem POP CP_QTY `^FXFIT827,1181` = tâm số bên dưới): căn trong ô đó, không xét
  đường kẻ → tâm cố định, giá trị dài ra thì nở đều 2 bên (không vừa thì giảm `^BY`); Chuẩn hoá chỉ thêm `^FXFIT` thường, ô phải gõ tay. Ô này **đổi theo DPI máy in** như toạ độ khác (02/12/2026: trước đó giữ nguyên → ZT610 600 dpi in barcode CP_QTY ra giữa tem, cạnh chữ UNIT-UPC). **Xem trước ITF số chữ số lẻ**
  (`ZplPreviewService.PadOddItf`, chỉ lúc vẽ): thêm 0 ở đầu như máy in (thư viện vẽ bỏ cả barcode, VD CP_QTY = `6`).
  Chữ thì căn bằng `^FB w,1,0,C` có sẵn của ZPL (mẫu tem tự làm, Toast không sửa). Mẫu carton Sling: `D:\Tem\TOAST\…\3 (Toast).prn`.
  **Nút Chuẩn hoá** (màn Mẫu tem, modal Sửa; `ZplNormalizer.cs`, `api/normalize/analyze|apply`, `js/label-template/zpl-normalize.js`, không DB):
  ZPL xuất từ ZebraDesigner (giá trị mẫu) → bảng chữ / barcode (theo y, x) → chọn biến (gợi ý từ label-variables.json + biến trong ZPL)
  + tick căn giữa (chữ: thêm `^FB<rộng ô>,1,0,C`, x = mép trái ô, đuôi `\5C&`/`\&`; barcode: thêm `^FXFIT`, bỏ `>:`/`>5`…) → xem trước Sau
  (giá trị thử = ô Nội dung) / Trước → "Dùng ZPL này" điền ô ZPL, người dùng tự Lưu. **Tắt căn giữa** (16/11/2026, người dùng chốt): ô đang căn
  giữa hiện tick sẵn, bỏ tick = tắt: barcode bỏ `^FXFIT` (in đúng `^FO` / `^BY` gốc), chữ: căn giữa ghi x cũ vào comment `^FXX<x>` trước
  `^FO` / `^FT` (máy in bỏ qua) → bỏ tick trả x, xoá `^FB` + đuôi + comment = ZPL như trước khi căn (kể cả đã Dùng ZPL / Lưu); không có comment
  (chữ ZebraDesigner căn sẵn, mẫu căn trước bản này) thì `^FB…,C` → `L` (căn trái trong ô). **Sửa chữ cố định** (16/11/2026, người dùng chốt): ô chữ không phải
  đúng 1 biến (kể cả `Model: {MODEL}`) thì ô Nội dung = chữ trên tem, sửa là ghi vào `^FD` (`Change.Text`); ô có biến thì Nội dung chỉ là giá trị thử.
  Có `^FH`: `^` `~` ký tự thoát ghi dạng mã (`\5E`), trong `^FB` thì `\` ghi đôi; chữ có dấu chỉ khi đang `^CI28`; trống / không ghi được thì báo, giữ
  nguyên. Barcode cố định không sửa (chọn biến). Đọc ZPL giải mã `^FH` để hiện đúng chữ. Đọc ZPL dùng chung `ZplLayout.cs` với `ZplBarcodeFit`.
  Bước 2 (chưa làm): tự gợi ý biến theo giá trị mẫu.
- **File thiết kế mẫu tem** (01/12/2026, người dùng chốt; 021_LabelTemplateDesign): `Toast_LabelTemplate.DesignFileName` + `DesignFile` (varbinary, `[JsonIgnore]`) lưu file
  ZebraDesigner `.nlbl` / `.lbl` (≤ 2 MB) kèm mẫu, **chỉ lưu trữ** (Toast không đọc, không cảnh báo lệch với ZPL). Màn Mẫu tem: cột File thiết kế = tên file (cắt ngắn), bấm tải về
  (`GET api/{id}/design`); modal Sửa: Chọn file / Bỏ file, ghi lúc bấm Lưu (`POST api/{id}/design` multipart, `api/{id}/design/delete`; mẫu khoá thì chặn). Nhân bản không mang file.
- **DPI** (20/11/2026, người dùng chốt; `Features/LabelTemplate/ZplDpi.cs`): chỉ **300 và 600 dpi** (bỏ 152 / 203 ở màn Máy in, Mẫu tem, xem trước).
  Mẫu tem chuẩn **300 dpi**; in ra máy 600 dpi thì Toast **nhân đôi ZPL lúc in** (đổi ZPL mẫu **trước** khi điền biến, để `^FXFIT` căn theo DPI máy in): toạ độ / cỡ chữ / khung / `^FB` / `^BY` /
  chiều cao barcode / `^PW` `^LL` `^LH` `^LS` `^LT` `~TA` `^FP`, ảnh `^GFA` (hex có nén / `:Z64:` / `:B64:`) phóng 2×2 rồi ghi lại `:Z64:` + CRC-16 (CCITT, khởi tạo 0,
  đã khớp file ZebraDesigner); chèn `^BY4,3,20^CFA,18,10` sau `^XA` (mặc định máy in tính theo điểm). Lệnh cài đặt (`^PR`, `~SD`, `^MM`…) và `~CC` / `~CD` / `~CT` (dòng đầu ZebraDesigner `CT~~CD,~CC^~CT~`, 27/11/2026) giữ nguyên.
  Lệnh không biết cách nhân (`^XG`, `^IM`, `^GF` dạng B / C…) → không đổi được, báo tên lệnh. **Mẫu 600 dpi in trên máy 300** (21/11/2026, người dùng
  cho làm cả chiều xuống): chia đôi cùng các lệnh đó, số lẻ **làm tròn ra xa 0** (`^BY3` → 2, QR độ phóng 5 → 3: vạch / nét không mảnh hơn mẫu, khác 0 thì ≥ 1;
  barcode không `^FXFIT` có thể rộng hơn mẫu ~1/3), ảnh gộp 2×2 → 1 (có điểm đen là đen), sau `^XA` chèn `^BY1,3,5` (font A 9×5 không thu được) → gần đúng,
  nên in thử. Người dùng vẫn định đưa mẫu về 300. DPI máy in: máy trong danh sách = `Toast_Printer.Dpi` (trống = 300), nhập IP tay / USB = ô **DPI máy in** trong modal
  Cấu hình máy in (`toast.print.config.dpi`, mặc định 300; `PrintTarget.Dpi`). Modal mở phiên: dòng Mẫu tem Box "300 dpi · đạt chuẩn" (mọi lệnh đổi được)
  / "600 dpi · đạt chuẩn" (gợi ý in thử trên máy 300) / lỗi "chưa đạt chuẩn" (DPI khác, lệnh không đổi được sang DPI còn lại) → không vào làm; dòng Máy in ghi DPI
  + "tem tự đổi 600→300 dpi" (server kiểm DPI máy in ở `session/start` / `resume`). Box in có đổi DPI: `PrintTarget` thêm "· 300→600 dpi" / "· 600→300 dpi".
  In khi mất mạng: `label/offline` trả `zplByDpi` (cả bản 300 và 600), trạm chọn theo DPI máy đang chọn. Xem trước vẫn theo DPI của mẫu. Cột `Toast_LabelTemplate.Dpi` DB vẫn mặc định 600
  (không đổi để khỏi migration), form / entity mặc định 300.
- **Font Arial trên máy in** (27/11/2026, người dùng chốt; `Features/Printer/PrinterFonts.cs`): mẫu tem gọi `^A@N,h,w,E:ARIAL.TTF` / `E:ARIALBD.TTF`
  (chữ ZPL thật, điền biến được; ZebraDesigner chọn Arial Windows thì xuất ảnh `^GFA`). File là **Arimo** Regular / Bold (OFL, cùng độ rộng chữ Arial, có tiếng
  Việt; Liberation Sans 2.x không có TTF dựng sẵn) nhúng trong dll (`Features/LabelTemplate/Fonts`, kèm `Arimo-OFL.txt`), không cần thư mục font trên server.
  Màn Máy in: nút **Font máy in** (modal chỉ IP + port, **không cần thêm máy in vào danh sách**, nhớ IP gần nhất ở localStorage `toast.printer.fontTarget`)
  + mục Font trong modal Thêm / Sửa (theo IP:port **đang nhập**, chưa cần Lưu) (27/11/2026, người dùng chốt; partial `Features/Printer/_PrinterFonts.cshtml`,
  JS `FontPanel` trong `printer.js`): Kiểm tra (`POST api/fonts` {ip, port}, `^XA^HWE:*.TTF^XZ`, đọc tới ETX) · Nạp / Nạp lại (`POST api/fonts/{key}/install` {ip, port},
  nạp vào đúng IP vừa Kiểm tra): đọc bộ nhớ trước (không đọc được hoặc thiếu chỗ thì **không nạp**), gửi `~DYE:<KEY>,B,T,<n>,,<byte>` nhị phân 1 kết nối
  (`TcpPrintService.SendBytesAsync`, 60 giây), hỏi lại `^HW` mỗi 2 giây tới 30 giây xem đúng tên + số byte; mỗi IP:port 1 lần nạp cùng lúc; log server ai nạp
  vào IP nào. Chỉ font trong danh sách, không tải file lên, không xoá file. Chỉ qua mạng (server tới được IP:port); USB / agent chưa làm. Không lưu DB.
  **Chưa thử trên ZT411 thật.**
  **Xem trước** (`ZplPreviewService.UsePrinterFonts`, chỉ lúc vẽ): thư viện chỉ truyền ký hiệu font vào `FontLoader` (`^A@` nào cũng là `"@"`, không biết tên file)
  → đổi `^A@…E:ARIAL.TTF` thành `^Aa`, `ARIALBD` → `^Ab` (máy in không có font tên chữ thường), `^CW<c>,E:ARIAL.TTF` thì `^A<c>` / `^CF<c>` đổi theo; FontLoader trả
  đúng file Arimo đã nạp vào máy in. `^A@` font khác vẫn vẽ DejaVu Mono.
  **Giãn ký tự `^FPH,g`** (01/12/2026, người dùng chốt; tem POP `{P_NUMBER}` / `{DESC}` `^FPH,3`): máy Zebra có, thư viện bỏ qua → `ZplPreviewService.ApplyCharGap` (chỉ lúc vẽ,
  chữ `^A@…ARIAL`, hướng N, 1 dòng) tách field thành từng ký tự: vị trí = HarfBuzz `SKShaper` như thư viện (có kerning, cluster = byte UTF-8) + g × thứ tự; căn `^FB` theo độ rộng
  thư viện dùng (mép trái + mép phải vùng mực, không kerning) + g × (n − 1) → `^FPH,0` vẽ y như không có. Chưa in thử máy thật `^FP` cùng `^FB` căn giữa. Việc tiếp (đã bàn): cột Font trong Chuẩn hoá + "Cả tem dùng Arial", cảnh báo thiếu font khi mở phiên.
- **Cắt biến `{KEY[a]}` / `{KEY[a-b]}`, `{KEY:UPC}`** (30/11/2026, người dùng chốt; `ZplVariables`): lấy ký tự thứ a (tới b, đánh số từ 1) của giá trị, biến vẫn là 1 ô `KEY`,
  vượt độ dài thì bỏ trống. Dùng cho **mẫu tem POP** (Công đoạn `POP`, tem thùng, file gốc `Tem POP SIGMA 16.08 300dpi (2).prn` + `Tem mã thùng POP (1).xlsx`):
  mọi chữ Arial (`E:ARIALBD.TTF`, riêng chữ cố định `UNIT-UPC:` là `E:ARIAL.TTF`), vị trí như bản gốc; biến `{P_NUMBER}` `{DESC}` `{CP_UPC}` (ITF + chữ) `{CP_QTY}` (ITF + chữ,
  in đúng như nhập) `{UNIT_UPC}` (UPC-A 12 số) lưu trong mẫu (mỗi sản phẩm 1 mẫu), `P.O.#{PO}` (chỉ nhập số) và `{WEEK_CODE}HP` (nhập tay số tuần + năm VD `4826`, hậu tố HP cố định trong mẫu; chữ `UNIT-UPC:` căn trái thẳng mép `4826HP`); dòng PO và mã tuần bám trái (`^FB…,L`, giá trị dài ra thì chỉ dài sang phải, người dùng chốt 01/12/2026) nhập lúc in.
  Số dưới UPC-A: máy in vẫn in UPC-A kèm số (giữ vạch dài 2 đầu + giữa), 4 ô `^GB…,W` phủ trắng số của máy in, in lại 4 cụm `{UNIT_UPC:UPC[1]}` `[2-6]` `[7-11]` `[12]`
  Arial Bold (vị trí tính theo `^BY5` tại x 193). Chưa in thử máy thật.
- **Phiên bản** (21/11/2026, người dùng chốt; `Data/AppVersion.cs`): cuối màn trạm `/toast` (chỉ màn này) 1 dòng `@IT-TEAM · ver 1.0.0 · 211126-0936 · 95d3ec8`
  = `<Version>` trong `Toast.Web.csproj` (tự tăng khi muốn) · giờ build theo giờ VN `ddMMyy-HHmm` (cùng kiểu tên thư mục deploy) · mã commit HEAD lúc build
  (target `ToastBuildInfo` ghi `AssemblyMetadata` BuildTime / Commit; không có git thì bỏ mã commit; code chưa commit không thể hiện). Không báo "có bản mới".
- `dotnet-ef` nằm ở `~/.dotnet/tools/dotnet-ef` (chưa có trong PATH).
- Mọi file `.sql` trong `db/scripts/` phải bắt đầu bằng `USE [svn_pentaho];` + `GO` **và** ghi tên bảng đủ 3 phần
  `[svn_pentaho].[dbo].[...]` (người dùng yêu cầu, chạy ở DB nào cũng vào đúng svn_pentaho). Script sinh bằng
  `migrations script <migration trước> --idempotent`, chèn dòng USE lên đầu, rồi thay `[dbo].[` → `[svn_pentaho].[dbo].[`,
  trừ: `REFERENCES [dbo].[...]` giữ 2 phần (khoá ngoại cùng DB); `EXEC sp_rename N'[dbo]...` → `EXEC [svn_pentaho].[sys].[sp_rename] N'[dbo]...`;
  `[sys].[...]` → `[svn_pentaho].[sys].[...]`. Người dùng chạy trong DBeaver bằng **Alt+X** (Execute SQL Script) vì có `GO`.
  Ngoại lệ: `db/scripts/check_dashboard.sql` (chỉ SELECT kiểm tra cấu hình dashboard) không dùng `GO`: DBeaver của người dùng báo `Incorrect syntax near 'GO'` (25/11/2026).
- **Data Protection** (`Program.cs`, 11/11/2026): `SetApplicationName("SigmaToast")` + lưu khoá ở `Toast:DataProtectionKeysDir` (mặc định Windows
  `C:\ProgramData\SigmaToast\DataProtection-Keys`, DPAPI máy; máy khác `<app>/keys`, gitignore; test dùng thư mục tạm). Trước đó khoá trong RAM / tách theo
  thư mục app → stop / start / deploy bản mới (thư mục mới) thì trang đang mở gửi lên bị **400** (antiforgery) và admin bị đăng xuất. Trạm còn tự hồi phục:
  POST bị 400 thì `refreshToken()` tải ngầm `/toast` lấy mã mới rồi gửi lại 1 lần (api, xem trước tem, gửi log).
- **Giờ** (20/11/2026, người dùng chốt): mọi chỗ lấy "bây giờ" dùng `ToastClock.Now` (`Data/ToastClock.cs`), **không dùng `DateTime.Now`**: giờ theo
  `Toast:TimeZone` (mặc định `Asia/Ho_Chi_Minh`, nhận cả tên Windows `SE Asia Standard Time`), không theo múi giờ máy server (cloud thường UTC).
  DB vẫn lưu giờ VN không kèm múi giờ (log dashboard / SP đọc giờ VN). Giờ UTC của Viindoo đổi bằng `ToastClock.FromUtc`. Đặt lúc khởi động
  (`Program.cs`), đổi phải khởi động lại; sai tên múi giờ thì app báo lỗi ngay. Máy trạm cũng phải đặt giờ VN (in khi mất mạng lấy giờ máy trạm).
  Sau này nhiều múi giờ: múi giờ theo xưởng, lúc đó mới bàn.
- Shell của người dùng là **fish** (dùng `set -x`, không dùng `VAR=... cmd`).

Lệnh thường dùng:

```fish
dotnet build
dotnet test
cd src/Toast.Web; dotnet watch --launch-profile http        # http://localhost:5128/toast, /admin (admin/demo123)
~/.dotnet/tools/dotnet-ef migrations add <Ten> -p src/Toast.Web -o Data/Migrations
~/.dotnet/tools/dotnet-ef migrations script --idempotent -p src/Toast.Web -o db/scripts/00X_<Ten>.sql
```

## Dữ kiện đã kiểm chứng (Viindoo / Twist)

- Viindoo = Odoo 16, gọi JSON-RPC (`/web/session/authenticate`, `/web/dataset/call_kw`).
- Toast **tự đọc Viindoo** bằng `Features/Viindoo/ViindooRpc.cs` (singleton, chỉ cho search_read / read / fields_get,
  search_read bắt buộc limit). Cấu hình mục `Viindoo` (Url, Db, Login trong appsettings.json; Password: user-secrets ở máy dev,
  `appsettings.Production.json` trên server). Màn Sản phẩm nhập default code → `product.product` (id, name, x_quantity_per_code
  → Pcs / box, phải > 0). WO (màn công nhân, màn In tem): `ViindooRpc.GetWorkOrderAsync` = `mrp.production` theo **đúng tên**
  (không ilike, thiếu tiền tố thì thêm `NM/MO/`), state done / cancel báo lỗi; trả name, state, product_id, product_code,
  product_name (tách từ "[mã] tên" của product_id), product_qty, origin. Test dùng Viindoo giả `tests/Toast.Tests/ViindooStub.cs`.
  Toast không còn gọi ViidooDBServiceAPI (SVN-Portal) — trước đây dùng `GetWorkOrder` (ilike + mới nhất, "đã hoàn thành" theo
  qty_producing) và `GetProductItemByCode` (đọc `product.template`, chỉ trả x_quantity_per_code).
- Máy in ở bảng riêng `Toast_Printer` (màn Dữ liệu → Máy in). Không dùng `SVN_Printer_Info` của Twist
  (không khoá chính, cột toàn nvarchar(MAX), trộn cả mẫu tem); `003_Printer.sql` có đoạn tuỳ chọn chép máy in từ bảng đó.
  Máy in không gắn dự án; xoá được cả máy đã in box (019_DropPrinterId, 25/11/2026, người dùng chốt: không cần biết tem in từ máy nào theo id; box / lần xác nhận chỉ giữ `PrintTarget`).
  In USB / TCP qua Node dùng agent cũ trên PC trạm `http://localhost:8021` (/health, /usb-printers, /print, /print-usb).
- Tiêu chuẩn đóng gói pcs/box = `product.product.x_quantity_per_code` (có thể trống/0, phải xử lý).
- `barcode` sản phẩm trên Viindoo trống; số box/carton không có trên Viindoo → Toast tự giữ.
- Barcode pcs là mã chung theo SKU (không serial) → chỉ chống quét sai mã, không chống trùng.
  1 barcode có thể dùng cho 2 sản phẩm (bản EN / EU, thấy trong twist_sku_alias.json) → không đặt unique Barcode.
- `Toast_Product` / `Toast_Package` nối với WO bằng cột `ProductId` (= product_id[0] của WO = product.product id trên Viindoo, không đổi; cùng giá trị với `product_id` của `SVN_ProductionInputLogs` / `ProductMapping`). Default code của WO
  tách từ chuỗi "[mã] tên" của product_id. Mở phiên: `x_quantity_per_code` Viindoo phải > 0 **và** bằng Pcs / box Toast, không thì
  chặn (người dùng chốt 09/11/2026, mọi sản phẩm; WO thử không đối chiếu).
- **Mã quét pcs** (`Toast_Product.ScanSource`, 012_ScanSource): `Barcode` = mã cố định cột Barcode; `LotId` = Lot ID của WO (đơn bán,
  `lot_id` của `GetLabelDataAsync`), dùng cho Toast Pouch / Sling (barcode trên pcs = đúng chuỗi Lot, Toast tự in). Không xác định được
  Lot → chặn mở phiên. Mã đã xác nhận lưu ở `Toast_SessionConfirm.ScanCode`; quét so với mã của lần xác nhận gần nhất, không phân
  biệt hoa / thường. WO thử: Lot giả ở `Toast:TestWo:LotId`.
- Twist: trạng thái quét lưu localStorage; master data trong `twist_sku_alias.json` (đã lệch Viindoo);
  in lỗi vẫn báo thành công; tìm lệnh SX bằng `ilike` + `limit 1`; mark_done mỗi box →
  NM/MO/04963 có 280 backorder (trước 27/08/2026 `TwistController.SubmitProduction` gọi thẳng ViidooDBServiceAPI `InputProductionByWorkOrderv2` sau mỗi box: ilike tìm lệnh, write qty_producing, button_mark_done, tạo backorder; từ f0c5115 chỉ ghi log, serial trống nên job đồng bộ bỏ qua). Đã đọc Viindoo 05/11/2026: cả 279 lệnh done đều tạo + xong trong ngày
  27/08/2026 10:50–11:58 giờ VN (Viindoo lưu UTC, +7), mỗi lệnh 2 pcs, cách nhau ~10 giây, người tạo Administrator (lệnh -001 do ViindooBot);
  commit f0c5115 lúc 11:37 cùng ngày → đợt chạy thử của Twist rồi tắt. -280 còn mở 39441 pcs, tổng đã làm 559.
  Code hiện tại (HEAD d790a5e): màn Twist chỉ đọc Viindoo (`GetWorkOrder`); đủ box → in tem → `SubmitProduction` chỉ INSERT log
  (serial '', `Not synchronized`); cả 4 job đồng bộ (Synch… / ReSynch…) lọc `serial_code` khác rỗng nên không đẩy. Đã đọc Viindoo 05/11/2026:
  sau 27/08 nhóm "Twist - F/G" chỉ có 2 lệnh done (06228: 6912, 05235: 3456), đều do **Staff PD** nhập tay 1 lần đủ lệnh → Twist thực tế
  không đẩy KQSX (chatter 06/11/2026: 06228 và 05235 do Staff PD **tạo lệnh mới không gắn đơn bán** (origin trống), sửa SL
  (06228: 12960 → 6912) rồi done trong ~1 phút → nhập tay trên Viindoo; lệnh theo đơn bán vẫn mở; tài khoản user "Staff PD" gắn nhân viên
  PD Engineer). Nhóm "Injection Twist - F/G" (Small Backplate WIP07-…) có ~1600 lệnh done do Administrator, ~mỗi giờ, đến nay: luồng
  khác (không phải màn Twist), không tìm thấy trong repo SVN-Portal.
- Màn công nhân: WO tìm đúng tên (`=`, không ilike); không có lệnh đúng tên (tên gốc đã tách backorder) thì lấy **lệnh đang mở mới
  nhất của nhóm cùng tên** (`procurement_group_id`), không cảnh báo (bỏ 09/11/2026; màn In tem vẫn báo) (Twist lấy backorder gần nhất
  bằng ilike + mới nhất). Cả nhóm xong hết → lỗi "đã hoàn thành hết (n lệnh, mới nhất …)"; màn chỉ xem (allowClosed) lấy lệnh mới
  nhất. Dict WO có `requested_name` = tên đã nhập. Kiểm thật: NM/MO/04963 → -280; NM/MO/03975 → xong hết (261). Sai barcode: báo đỏ "Mã sai." (không nêu chi tiết), không tính,
  vẫn quét tiếp. Mỗi WO 1 box Open.
- Đuôi `-001`, `-002`… là **backorder**: mỗi lần báo xong 1 phần (mark_done), lệnh gốc đổi tên thành `-001` (done),
  phần còn lại sang lệnh mới `-002`… (đã đọc NM/MO/04963: `-001`..`-279` done, `-280` còn mở 39441 pcs; tìm
  `NM/MO/04963` bằng ilike trả về `-280`). Backorder do tài khoản API `sigma123` ("Administrator") tạo mỗi lần nhập kết quả qua
  ViidooDBServiceAPI (`ViindooProductionService`: qty_producing → button_mark_done → mrp.production.backorder → action_backorder);
  lệnh gốc do ViindooBot tạo lúc xác nhận đơn bán. Lệnh cũ đổi tên -00x và giảm product_qty về số đã làm, phần còn lại sang lệnh mới.
  Chạy thử: tự thêm máy in ở màn Máy in (VD 127.0.0.1:9100), PIN leader 1234.
- **3 loại mã, không lẫn**: Product ID (`924`, khoá số Viindoo) · **default code** = mã nội bộ Sigma (`FG-TRO-CE-0001-00`,
  `product.default_code`, = `product_code` của WO; cột `DefaultCode` ở `Toast_Product` / `Toast_LabelTemplate` /
  `Toast_Package`, giao diện ghi "Mã sản phẩm"; 007 đổi tên từ `PartNumber`) · **part number của khách** = mã Toast đặt, in lên tem
  (`HW0032`, `product.x_custcode` "Mã Khách Hàng"; chỉ 924 / 1309 có, không unique: 585 khách khác cũng `HW0151`; chưa API nào trả về).
  Model number (`TDC300`) không có trên Viindoo (tem Toast cũ SVN-Tools ghi cứng theo part number). Part number khách làm ở giai đoạn in
  (người dùng sẽ bảo): biến đã có giá trị trong mẫu thì dùng, chưa có thì tự điền.
- **Mỗi sản phẩm 1 mẫu tem**, tìm theo default code: `Toast_LabelTemplate.DefaultCode`
  = `Toast_Product.DefaultCode` + Type (Box) + Operation mặc định. Người dùng tự thêm mẫu cho mã mới, không cần nhân bản / dùng chung.
  (005_TemplateLink cho sản phẩm chọn mẫu dùng chung + biến riêng sản phẩm, đã chạy rồi bị bỏ; 006_RevertTemplateLink đảo lại.)
  Giá trị biến `{KEY}` lúc in (`LabelVariableResolver`): giá trị lưu trong mẫu >
  nguồn tự động ở `src/Toast.Web/Configs/label-variables.json` (giống SVN-Portal; `wo`, `product`, `package` = box, `system`;
  `Optional: true` = được để trống, in ra rỗng) > thiếu. Mẫu Box còn biến không có nguồn
  thì màn công nhân chặn quét. Thông tin WO lúc đóng box lấy từ `WorkOrderReader` (nhớ RAM 12h khi mở WO, hết thì đọc lại Viindoo).
- **PO / Lot** (đã đọc Viindoo 03/11/2026): không có trên WO (`lot_producing_id`, `x_Svn_customer_SN` trống). Nằm ở đơn bán:
  WO `origin` (lệnh con thì origin = lệnh cha, lần lên) → `sale.order.x_ERP_PO`, `x_LotID`: chuỗi nối dấu phẩy, mỗi giá trị ứng
  1 dòng `order_line` theo thứ tự (cùng sản phẩm có thể nhiều dòng / nhiều PO). ViidooDBServiceAPI có `GetSaleOrderByName`;
  Whoop (SVN-Tools `getPoNumber`) làm theo đường này. Đơn Toast hiện ghi PO `1`/`125`, Lot trống; Toast cũ (SVN-Tools) nhập tay.
  Đã làm (`ViindooRpc.GetLabelDataAsync` / `PickPerLine`, gộp vào WO trong `WorkOrderReader`): chỉ hiển thị / tự điền, không lưu DB.
  **Đơn n dòng phải có đúng n PO và n Lot ID** (16/11/2026, người dùng chốt; chỉ đếm dòng, không cần biết sản phẩm; `CountProblem`):
  PO và Lot **xét riêng**: thiếu bên nào thì bên đó để trống, bên kia vẫn lấy (người dùng chọn, modal: PO ✓ / Lot ✗); 1 giá trị cho đơn nhiều
  dòng cũng là thiếu; cả màn Tra cứu đơn bán. Ô trống (`A,,C`) không tính là giá trị (dù nằm ở dòng nào). Không xác định được dòng của WO → trường đó để trống. Lý do ở cảnh báo + `po_problem` / `lot_problem`;
  lấy được thì `po_line` / `lot_line` = "S00694 dòng 3/5". Sản phẩm ở nhiều dòng với giá trị khác nhau →
  **đoán dòng theo số lượng** (Viindoo không lưu WO thuộc dòng nào: `stock.move.sale_line_id` của WO trống, move của các WO gộp
  thành 1 move trước khi chia cho dòng giao): mỗi dòng sinh 1 nhóm WO (`procurement_group_id`, lệnh gốc + backorder), tổng SL nhóm =
  SL dòng (đã kiểm S00589: 03973..03977 = 300/1800/3100/3000/600). Trùng SL → ghép theo thứ tự id nhóm (người dùng chốt 06/11/2026: sản phẩm + SL + id tăng dần là đủ, không cần chọn tay). Ghép được thì
  không cảnh báo (bỏ 16/11/2026); không khớp → để trống. S00589 = Toast TG3 Pouch (1341), 5 dòng / 5 PO, Lot chung `0001-0-0626`;
  S00396: Lot `PVT`, PO `101`.
- **Tem Box Toast** (mẫu người dùng gửi 03/11/2026): biến `{P_NUMBER}` (đổi từ `{PART_NUMBER}` 16/11/2026; x_custcode, mẫu có giá trị thì dùng mẫu), `{PO}`, `{LOT_ID}`
  (đơn bán), `{QTY}` (= Pcs / box của Toast_Product, màn Sản phẩm điền từ x_quantity_per_code), `{MODEL}`, `{PART}` (mô tả tiếng Anh,
  không phải mã), `{DESC}` (mô tả tiếng Pháp) người dùng tự điền trong mẫu, trống thì báo thiếu. Mã vạch PO trong mẫu đó đang ghi cứng
  `>:PO>5123456` (đã báo người dùng). Chưa làm serial.
- **/toastv2** (`Features/StationV2`): màn nháp chỉ xem để đánh giá dữ liệu tem: nhập WO → dữ liệu Viindoo (WO, mã khách, đơn bán, PO,
  Lot, x_quantity_per_code), sản phẩm + mẫu tem Toast, bảng biến (giá trị, lấy từ đâu, THIẾU), xem trước tem. Không quét / in / ghi DB.
  Mở được cả WO đã hoàn thành / huỷ để thử (`allowClosed`, không nhớ vào RAM; /toast vẫn chặn).
  Khi đúng ý sẽ đưa cải tiến sang /toast. Mở thẳng được bằng `/toastv2?wo=...`.
- **Màn In tem** `/admin/print`: `api/wo` đọc qua `WorkOrderReader.ReadAsync(allowClosed: true)` (có mã khách, đơn bán, PO, Lot +
  cảnh báo; WO đã xong / huỷ vẫn mở để in bù). Đổi WO / Điền lại: biến tự điền lấy lại theo WO mới, biến nhập tay giữ giá trị đã gõ.
- **Tra cứu đơn bán** `/admin/sale-order` (`Features/SaleOrderLookup`, menu Tra cứu → Đơn bán, `ViindooRpc.GetSaleOrderOverviewAsync`):
  nhập `589` / `S00589` → dòng đơn (PO / Lot / deadline tách theo dòng), các nhóm WO có origin = đơn (gom theo procurement_group_id:
  số lệnh, tổng SL, lệnh đang mở / mới nhất) ghép với dòng theo SP + tổng SL (trùng SL theo thứ tự), nhóm không khớp liệt kê riêng.
  Lệnh con (origin = lệnh khác) không hiện. WO link sang /toastv2. Chỉ đọc.
- **Tra cứu lệnh sản xuất** `/admin/work-order` (`Features/WorkOrderLookup`) và **sản phẩm Viindoo** `/admin/viindoo-product`
  (`Features/ProductLookup`): danh sách lọc dự án / loại / trạng thái + chi tiết (WO: PO / Lot, nhóm backorder, NVL; sản phẩm: BoM,
  WO mở, đơn bán gần đây, Toast đã có quy cách / mẫu tem chưa). Phân loại `Features/Viindoo/ViindooCatalog.cs`: dự án + loại tách
  từ tên nhóm sản phẩm (`"Toast - F/G"`, `"Sandford- WIP"`, `"Nguyên vật liệu TOAST"`, `"Twist FG"`); khách + loại con (từ khoá
  trong tên SP, VD Toast Dock / Case / Sling / Pouch) ở mục `ViindooProjects` trong appsettings.json.
- **Khách hàng**: Viindoo không có khách cuối — 641 đơn bán (S00041..S00693) toàn công ty nội bộ (Sigma Worldwide Asia Limited 590,
  -I/C Entity- …). Nhóm sản phẩm có: Toast, Twist, Injection Twist, Walter (+ Inbox, WYW), Astro, Sakura, SPA, POP, Injection POP,
  Saddle, Sandford, Solar, ITA002, Sling × F/G / WIP / Raw MAT. Mã: `FG-<dự án>-<CE/SP>-…` (TRO = Toast, AST = Astro, RAI = Sakura,
  SOL = Solar, SF = Sandford); Twist / Walter dùng SKU khách làm mã (Walter `810114…` = mã Whoop ở SVN-Tools → đoán WHOOP).
  Đoán khác (chưa xác nhận): Sakura / SPA = Kobo, POP = Belkin, Saddle = Zebra.
- **Toast = client code "Trio"**. Bản vẽ tem chính thức (`~/work/SigmaDocument/RE__Trio_-_TG3_Pouch_Sling_-_New_packaging_design_/`,
  SVN-POUCH-030 / SVN-SLING-018, 20/08/2026): Pouch = "Toast Go 3 Holster / Étui" SKU **HW0151**, model **TGP300**; Sling SKU
  **HW0169**, model **TGS300**. **Quy tắc Lot ID**: EVT / DVT / PVT cho các đợt thử (vì vậy S00396 Lot = `PVT`); hàng MP dạng
  `XXXX-X-XXXX` = `<Mfg Lot 0001, tăng khi đổi quy trình>-<Rework 0/1>-<MMYY sản xuất>` (VD `0001-0-0626` = tháng 06/2026).
  Lệch: Viindoo ghi `x_custcode` HW0151 cho 1309 "FG DCT3 Dock" (theo bản vẽ HW0151 là Pouch) — chưa rõ bên nào sai.
- **WO thử** `Toast:TestWo` = `NM/MO/991144` (không có trên Viindoo), sản phẩm thử Viindoo product ID `9999` (phải tạo ở màn
  Sản phẩm + mẫu tem Box). Mở WO này không gọi Viindoo, quét / in tem như thật, không bao giờ ghi log dashboard.
- **Sigma-Dashboard** (`SVN-Portal/Sigma-Dashboard`, /dashboard) chỉ đọc `SVN_Production_result_Viindoo`
  (Operation × ngày × ca × Time1..5, ca ngày 08–20, đêm 20–08). Bảng này do SP trong DB ghi:
  `SVN_Sync_Production_By_Hour` lấy lệnh done trên Viindoo (`SVN_mrp_production_1`, +7h) cho mọi Operation
  **trừ Toast%/Astro%/POP**; `SVN_Sync_Production_By_Hour_1s` lấy **`SVN_ProductionInputLogs`** (không lọc status/serial,
  theo `date_finished`) cho **Toast%/Astro%/Twist%**, chỉ ca hiện tại, được SVN-Portal gọi khi mở màn biểu đồ.
  Cần: Operation có target trong `SVN_Target` + `ProductMapping` (product_id → Operation). Twist ghi 1 dòng log / box
  (serial trống → job đồng bộ Viindoo bỏ qua); từ commit f0c5115 (27/08/2026) Twist không gửi KQSX lên Viindoo nữa.
  Cơ chế hiển thị (đọc code 06/11/2026, `Sigma-Dashboard/Services/Helpers/HomeControllerHelper.SummaryData`, trang tự gọi
  `GetFullDashboardData` mỗi 10 giây, số card đổi thì reload): Operation hiện khi đủ 3 điều kiện: (1) có trong JSON `SVN_AppSetting_v1`
  nhóm `OperInfo` (lọc theo company: hậu tố (SM)/(ITA)/(BT)); (2) SP `SVN_Pro_CalTarget_Viindoo(@date_time, @shift)` trả target cho
  ngày + ca (target ngày: màn /DailyTarget → `SVN_target`); (3) bảng `SVN_Production_result_Viindoo` có dòng `Type_value = 'Target'`
  ngày đó với Time1..5 khác 0 (target giờ: màn /HourlyTarget, tạo kèm dòng `Production Qty` + `NG_Qty` = 0). Line = cột Product của dòng `Man Q'ty` ngày + ca đó ("line " + Product, bỏ ".0"; có dòng mà Product trống = "line 1"), nhập ở /HourlyTarget (Excel cột 12 "Line"). Menu `MasterOperList` (SVN_AppSetting), VD `Twist-line 1`: lọc OperInfo theo MasterOperation = phần trước "-", rồi giữ card có `"Twist-line 1".Contains(Line)`. Ca: `Hour >= 20` = Night; khung giờ ca ở `SVN_AppSetting_v1` nhóm `SectionConfig`. Sigma-Dashboard **không** gọi SP đồng bộ:
  `SVN_Sync_Production_By_Hour_1s` (log → Production Qty) chỉ được SVN-Portal `HomeController.ProductionResultV2` /
  `GetDataByOperAndWCMainDashBoardV1` gọi; `SVN_Sync_Production_By_Hour` không có ai gọi trong repo (đoán là job SQL, chưa kiểm).
- Log Toast hiện có (đọc 02/11/2026): `ProductMapping` có 8 sản phẩm Toast (924, 925, 951, 952, 1309, 1310, 1312, 1313),
  mỗi sản phẩm 1 Operation `Toast-<mã>`. NM/MO/06229 (951) có 2–6 dòng log/ngày (20–520 pcs), serial trống,
  `Not synchronized`, product_type `none`, total_qty = SL WO, component_list `[]`, API_function `localhost:8026/.../
  InputProductionByWorkOrderv2`, wo_code `-003`..`-022` tự đánh số (Viindoo vẫn chưa tách lệnh) → khớp màn SVN-Portal
  "Nhập kết quả sản xuất" `/Production` (`ProductionController.InputProductionResult`, isInputToViindoo=false): có người nhập
  số lượng theo đợt, leader chỉ sửa/xoá dòng cho khớp thực tế. Toast ghi log thì phải ngừng nhập Toast ở màn đó (tránh cộng đôi).
- SVN-Tools (`~/work/SigmaDocument/SVN-Tools`) đã có hệ thống Toast cũ: `SVN_Toast_Serial_Info` (serial từng pcs, FCT/FQC),
  `SVN_Astro_Label_Data` (EmployeeID 'toast', package/pallet), SP `SP_Toast_*`. Chưa rõ quan hệ với dự án này.
- **Toast ghi log dashboard** (đổi 21/11/2026, người dùng chốt: dashboard = **đúng số pcs đã quét**, kể cả box đang dở; quét 84 thì hiện 84):
  dòng `SVN_ProductionInputLogs` **đi theo kiện** (`Toast_Package`, hiện là box), `PackageService.SyncDashboardLogAsync` gọi sau mỗi lần số pcs / trạng thái
  kiện đổi, cùng 1 lần lưu (`ToastDbContext.PendingInputLogs`: lưu xong mới gán id dòng mới vào `InputLogId`, 2 lần lưu trong 1 transaction).
  Kiện có pcs đầu tiên (lô quét gửi lên server) → tạo dòng; mỗi lô / đóng kiện → product_qty = pcs, date_finished = giờ nhận lô / giờ đóng, wo_code = lệnh
  hiện tại (serial `''`, product_type `none`, state `Used`, status `Toast`, master_wo_code = nhóm lệnh). **Lần vào làm khác** (lần xác nhận `Toast_SessionConfirm`
  khác: phiên mới, mở lại phiên chưa đẩy KQSX hôm sau, máy khác; vào lại không xác nhận thì không) làm tiếp kiện dở → dòng cũ **chốt** (giữ số + giờ, id vào
  `InputLogPrevIds`), phần pcs mới vào **dòng mới** (VD hôm qua 7, hôm nay 3: 2 dòng, tổng 10). `InputLogConfirmId` = lần xác nhận của dòng hiện tại
  (018_PackageInputLogs). Sửa tay (Menu → Box, màn Đóng gói) chỉ đổi số, giữ giờ: dòng hiện tại = Qty − dòng đã chốt; giảm quá thì bớt dòng đã chốt từ mới
  về cũ, về 0 thì xoá. Xoá kiện → xoá hết dòng; admin mở lại kiện → giữ dòng. Box mất kết nối → giờ trạm đóng box. Không tách theo giờ / ca dashboard
  (người dùng: công nhân không làm ngoài giờ). Công tắc `Toast:WriteDashboardLog` (mặc định tắt) / WO thử: không tạo dòng (dòng có sẵn vẫn sửa / xoá).
  Twist (SVN-Portal `TwistController.SubmitProduction`) thì chỉ INSERT 1 dòng khi box đủ + in được, không sửa / xoá.
  SP dashboard `SVN_Sync_Production_By_Hour_1s(@add_hour)` (đọc 21/11/2026): tính lại **cả ca hiện tại** (giờ máy DB, ngày 08–20 / đêm 20–08) từ mọi dòng theo
  `date_finished + @add_hour`, ca đã qua giữ số lần chạy cuối; chỉ chạy khi mở màn biểu đồ SVN-Portal; khung Time1..5 ngày 08:00 / 10:10 / 12:30 / 15:10 / 18:00,
  đêm 20–22, 22:10–23:30, 00:30–03:00, 03:10–05:30, 06:00–08:00 (**khoảng hở** đêm không được tính).
  Đẩy KQSX Viindoo tách riêng, làm sau (người dùng bấm tay hoặc chạy theo lịch, hướng đối soát Toast − Viindoo, thừa thì unbuild). Không có chức năng thêm kiện bằng tay.
  Bảng log map bằng `ExcludeFromMigrations` (migration không đụng); SQLite chạy thử tạo bảng giả trong `DevSqlite`.
- **Phiên làm việc** (màn /toast, `Features/Station/SessionService.cs`, bảng `Toast_Session` + `Toast_SessionConfirm`, 008_Session):
  nhập WO → modal mở phiên (`/toast/api/session/check`): **bảng** Mục · Giá trị · icon (16/11/2026, `CheckItem(Status, Label, Value, Hint)`, thứ tự
  cố định: Lệnh SX · BoM · Sản phẩm · Pcs / box · Mã quét pcs · **PO** · **Lot ID** · Mẫu tem Box · Máy in; dòng lỗi nền đỏ; cảnh báo = `notes` dưới bảng;
  không hiện giá trị tem nhưng vẫn lưu vào lần xác nhận). PO / Lot luôn hiện: "giá trị · S00694 dòng 3/5", mẫu tem lưu sẵn thì "(giá trị trong mẫu tem)",
  thiếu = "Chưa có PO" — lỗi khi mẫu tem dùng biến không Optional (Lot: hoặc sản phẩm quét theo Lot), không thì cảnh báo. WO thử PO / Lot:
  `NM/MO/991144` + `01`..`10` (`Features/Station/TestWoCases.cs`, đơn bán giả `S-THU-xx`); WO thử gốc lấy `Toast:TestWo:Po` / `LotId`.
  **Leader sửa PO / Lot** (16/11/2026, người dùng chốt; **nút Sửa tạm ẩn** 26/11/2026, code sửa vẫn giữ): nút Sửa ở dòng PO / Lot ID (luôn có, kể cả đang ✓) → chọn giá trị trên đơn
  (`po_choices` / `lot_choices`: đủ số lượng = các dòng của sản phẩm "S00694 dòng 3/5 · 300 pcs", thiếu = các giá trị có trên đơn), nhập tay, hoặc
  bỏ sửa; cần PIN leader (`Toast:RequireLeaderPin`, PIN đúng dùng thêm 2 phút). Dòng thành ✓ "giá trị · Leader sửa", thắng cả giá trị lưu trong mẫu
  tem; Lot sửa thì mã quét pcs đổi theo. Lưu `Toast_SessionConfirm.EditedPo` / `EditedLotId` (016_SessionEdit) + giá trị tem của lần xác nhận →
  tem in giá trị đã sửa (in lại box cũ của phiên cũng ra giá trị mới, người dùng chấp nhận). Vào lại phiên Open của lệnh: dùng tiếp giá trị đã sửa
  ở lần xác nhận trước, không cần PIN lại; lệnh mới (backorder) đọc lại đơn bán. Màn Phiên làm việc: badge "Leader sửa" + giá trị ở lần xác nhận.
  Danh sách kiểm tra ok / warn / error / info (lệnh mở, **BoM** = `bom_id` của WO,
  quy cách, barcode pcs, mẫu tem Box, biến tem không Optional phải có giá trị; biến package / system không kiểm) + giá trị tem → tick (mặc định đã tick, 06/11/2026) +
  máy in (dòng Máy in gọn: tên · IP:port · dpi · giao thức, không mã máy in, 26/11/2026) + mã NV `SVN` + 4 số (không PIN) → `session/start`. Mỗi **lệnh (backorder)** 1 phiên Open, khoá theo `ViindooMoId` (id lệnh,
  WO thử theo tên); người dùng chốt 09/11/2026: -001 / -002 là 2 phiên (thực tế lệnh chỉ tách khi chính máy đang làm đẩy KQSX). Mở lệnh mới
  của nhóm mà phiên lệnh trước còn mở → cảnh báo trong modal, vào làm thì tự kết thúc phiên đó (EndedBy "Tự động: …"). Box dở vẫn theo
  **nhóm lệnh** (011_SessionGroup: `Toast_Session.WoGroup` / `Toast_Package.WoGroup` = tên nhóm `procurement_group_id`, WO thử bỏ đuôi -00x):
  mở phiên lệnh mới thì xét **box mới nhất của nhóm** (số box lớn nhất): Open và Qty < pcs/box → chuyển sang lệnh hiện tại quét tiếp
  (kể cả box đã đóng rồi bị mở lại, người dùng chấp nhận); đã đóng hoặc đủ / vượt → để nguyên ở lệnh trước, lệnh mới mở box mới. Số box liên
  tục theo nhóm. Màn Đóng gói: mở / đóng box tự do, chỉ chặn 2 box Open cùng 1 lệnh (trạm quét vào box Open của lệnh). Sau này
  đẩy KQSX chỉ tính box đã đóng, Toast đổi tên lệnh trong phiên / box thành -00x cho khớp Viindoo (chưa làm, bàn sau). 2 line chạy 2 WO
  cùng sản phẩm = 2 nhóm → phiên / box dở riêng; **vào lại phiên** (20/11/2026, người dùng chốt):
  cùng máy đang giữ phiên (`DeviceId`) + phiên còn Open (tải lại trang, Thoát rồi mở lại WO) → **vào thẳng, không hỏi lại** (`session/resume`,
  `SessionService.ResumeAsync`: không ghi lần xác nhận, dùng mã NV / giá trị tem / PO / Lot sửa của lần trước; vẫn kiểm tra ngầm: có lỗi, chưa chọn máy in,
  mã quét pcs đổi → modal); **vẫn xác nhận** khi mở phiên mới, **máy khác** (chuyển phiên sang máy này), **mở lại phiên đã kết thúc** (ca khác vào làm).
  Mỗi lần xác nhận 1 dòng SessionConfirm (mã NV, máy in, giá trị tem JSON, cảnh báo). Quét chỉ
  được khi WO có phiên Open. Box đóng ghi **`SessionId`** (phiên đóng box; 014_PackageSession thay `SessionConfirmId`, người dùng chốt
  09/11/2026: chỉ cần biết box thuộc phiên nào, **không cần in lại giống hệt**); tem (in tự động + in lại) = mẫu tem hiện tại + giá trị
  của lần xác nhận **mới nhất của phiên đó** thắng giá trị đọc lại, ngày giờ = giờ đóng box (không lưu ZPL).
  **Menu F2** (hoặc nút Menu, luôn hiện; thay mọi nút cũ trên màn) khoá PIN leader (`/toast/api/pin`), PIN đúng thì 2 phút sau khi
  đóng menu không hỏi lại. PIN = `Toast:LeaderPin`; `Toast:RequireLeaderPin` = false thì không hỏi PIN, API bỏ kiểm (mặc định true; server nhận ngay, màn /toast phải tải lại). Ô (bấm số theo thứ tự đang hiện): Máy in · **In tem** · (chỉ trong phiên) Box (chọn box → In lại
  `box/{id}/reprint` · Đóng box thiếu · Sửa số pcs · Xoá, bấm 2 lần). **Số bản tem mỗi box** (20/11/2026, người dùng chốt): nút − / + trên thanh trên cùng,
  bên phải thẻ máy in (`st-box-copies`, chỉ trong phiên, **không cần PIN, không qua Menu**; bấm xong con trỏ về ô quét để Enter của máy quét không bấm nhầm),
  1–10, > 1 tô vàng; **không lưu**, mỗi lần vào làm việc là 1; áp cho box đủ hàng / Đóng box thiếu / in khi mất kết nối (gửi kèm `copies` ở lô quét / Menu,
  server `StationOptions.BoxCopies` giới hạn 1–10); **In lại luôn 1 bản**. **Không còn ô Kết thúc** (11/11/2026; API `session/{id}/end` vẫn còn):
  phiên **tự chốt theo ca** (19/11/2026, người dùng chốt, **bỏ hẳn** tự kết thúc theo giờ không hoạt động `AutoEndInactiveHours`) hoặc admin
  bấm Kết thúc. **Ca** `Toast:Shifts` = danh sách `{Name, Start, End, CloseAt}` (`Features/Station/Shifts.cs`: `ShiftOptions`, `ShiftRules`;
  số ca / giờ tuỳ ý, tối đa 10; công ty: Ngày 08:00–18:00 chốt 00:00 hoặc 06:00 hôm sau, Đêm 20:00–08:00 chốt 12:00 hoặc 18:00 hôm sau;
  2 ca **không bao giờ** làm chung / làm tiếp WO của nhau). Phiên thuộc ca **bắt đầu gần nhất trước giờ mở phiên** (đặt Start sớm hơn giờ làm
  thật cho công nhân đến sớm; tăng ca sau End vẫn thuộc ca đó tới khi ca kế bắt đầu); lệnh có phiên trước trong nhóm (`WoGroup`, kể cả đã kết
  thúc) thì theo ca của phiên đó (ca không còn trong cấu hình thì theo giờ). Giờ chốt = lượt ca (lần gần nhất tới Start ≤ giờ mở) + (CloseAt − Start)
  mod 24h; ≤ giờ mở (chỉ khi theo ca phiên trước / 1 ca đến sớm) thì + 1 ngày; CloseAt trống = ca đó không tự chốt. **Lưu lên phiên lúc mở**
  (`Toast_Session.Shift` / `CloseAt`, 017_SessionShift): sửa cấu hình chỉ áp cho phiên mở sau, phiên cũ CloseAt null không tự chốt.
  `SessionAutoEndService` mỗi phút gọi `SessionService.EndDueAsync(now)`: phiên Open có `CloseAt <= now` → `EndAsync(closeOpenBox: false)`
  lần lượt từng phiên (lỗi 1 phiên không chặn phiên khác) (**giành phiên** bằng `UPDATE … WHERE Status = Open` trong `EndAsync`, 25/11/2026: 2 app cùng DB / admin Kết thúc
  đúng lúc tự chốt thì chỉ 1 nơi kết thúc + đẩy KQSX, nơi kia báo "Phiên đã được kết thúc ở nơi khác."; mỗi lần tự chốt / lỗi ghi 1 dòng vào file log trạm, Máy = `server`,
  sự kiện `session.autoEnd`, KQSX Lỗi / Lệch = cảnh báo), box dở giữ lại, KQSX theo `Toast:PushProduction` (Auto đẩy ngay / Manual Chờ đẩy /
  Off Chưa nhập, không có chế độ riêng); EndedBy "Tự động: chốt ca Ngày (00:00)". Server tắt đúng giờ chốt: bật lại thì lần kiểm tra đầu (sau 1 phút)
  chốt bù. Kiểm tra cấu hình (`ShiftRules.Check`, server là nguồn duy nhất, màn Cài đặt gọi `POST settings/api/shifts`, Lưu kiểm tra lại):
  **lỗi** = tên trống / > 20 ký tự / trùng, giờ trống / sai dạng (nhận `08:00`, `8:00`, `8h`, `8h30`, `08.30`, `24:00` = 00:00, lưu HH:mm),
  Start = End, 2 ca cùng Start, > 10 ca, giờ chốt trùng Start / nằm trong giờ làm / trước khi ca kế bắt đầu (phiên tăng ca sẽ bị chốt hôm sau giữa
  giờ làm; 1 ca thì không xét điều này); **cảnh báo** = ca chồng giờ ca kế (đúng nếu cố ý cho ca kế đến sớm), không có ca nào. Mỗi ca 1 dòng
  giải thích. **Mở lại phiên chưa đẩy**: lệnh (cùng `ViindooMoId`) không có phiên Open nhưng có phiên Ended KQSX **Lỗi / Chờ đẩy / Chưa nhập (Off)** (chưa đẩy lên Viindoo, lệnh chưa tách) → vào làm mở lại
  đúng phiên đó (Open, xoá EndedAt / EndedBy / Push*, **giữ PushDetail** để đối chiếu `lastSent`, gán lại ca) thay vì phiên mới (KQSX đẩy tổng box
  đã đóng của cả lệnh: 2 phiên cùng lệnh → đẩy đôi / Lệch); modal báo "Lệnh có phiên #n chưa đẩy KQSX (Lỗi): vào làm sẽ mở lại phiên đó…"; WO thử
  không mở lại. Modal mở phiên có dòng **Ca** sau Lệnh SX ("Ngày · tự chốt 00:00 20/11",
  "không tự chốt", phiên đang mở thì ca của phiên). Màn Phiên làm việc: cột **Ca** + giờ chốt (cả modal chi tiết). Cột Inactive vẫn giữ để xem.
  IIS phải chạy liên tục (app pool AlwaysRunning + Idle Time-out 0, site Preload Enabled, cài Application Initialization), không thì app tắt khi không
  ai truy cập và tác vụ dừng. Quét khi không có phiên mở (VD tab quên tắt qua đêm, sau giờ chốt) → `needSession`, lần quét không tính, trạm mở lại
  modal xác nhận theo tên nhóm lệnh (`wo.group`), ca mới xác nhận mã NV của mình.
  **Đếm ở trình duyệt, gửi theo lô** (11/11/2026, 015_SessionDevice): trạm tự so mã (mã quét của phiên) và đếm ngay, pcs nằm trong hàng chờ
  localStorage `toast.station.outbox:<nhóm lệnh>` ({group, productId, barcode, fromSeq, toSeq}; số thứ tự `toast.station.seq:<nhóm>`); **gửi khi đủ box** hoặc khi còn ≥ `Toast:ScanSyncEvery` pcs chưa gửi (0 = chỉ khi đủ box; trạm nhận khi tải lại trang) + trước Menu → Box +
  Thoát + khi vào lại phiên (còn gì gửi nấy) + ngừng quét `Toast:ScanSyncIdleSeconds` giây (mặc định 30, 0 = tắt) + lúc trang đóng (`pagehide`, fetch keepalive,
  chỉ pcs lẻ của box đang quét; hàng chờ vẫn giữ, mở lại gửi lại, server bỏ seq đã nhận). Trình duyệt bị tắt ngang mà máy đó không mở lại WO thì pcs chỉ nằm ở máy. `scan` nhận lô (`count`, `fromSeq`/`toSeq`, `deviceId`): đóng + in từng box đủ (lô lúc mất mạng có
  thể nhiều box, in bù), bỏ phần số thứ tự ≤ `Toast_Session.LastScanSeq` (không cộng đôi). **Máy giữ phiên** `Toast_Session.DeviceId` (mã ngẫu nhiên
  `toast.station.device`): máy xác nhận vào làm thì giữ phiên (cùng máy mở phiên mới của nhóm thì chép LastScanSeq từ phiên trước); lô của máy
  khác → `otherDevice`, trạm bỏ hàng chờ (không cộng thừa). Gửi lỗi → giữ hàng chờ, quét tiếp, thử lại mỗi 5 giây khi đủ box. Modal mở phiên báo
  "phiên đang ở máy khác". 1 WO chỉ làm ở 1 tab trên 1 máy (`navigator.locks` theo nhóm lệnh, khoá lúc bấm Vào làm việc, nhả khi rời màn quét); tab khác làm WO khác được. Không gửi seq / deviceId (test) = 1 lần quét như cũ. Server chỉ thấy hoạt động khi
  đủ box (Inactive tính từ box đóng gần nhất).
  **In khi mất mạng** (11/11/2026): icon mạng trên trạm (chỉ icon, chữ ở title; `/toast/api/ping` mỗi 10 giây = gọi được server **và** server chạy được `SELECT 1` trên DB trong 3 giây (kết nối ADO riêng từ `GetConnectionString()`, không qua EF để mất DB không in lỗi EF mỗi lần ping; đang mất mạng thì ping 30 giây / lần, sự kiện `online` của trình duyệt thì ping ngay), vì máy dev chạy server localhost + DB công ty qua mạng; không gọi được / 502–504 / ping lỗi = mất mạng; **500 = server lỗi, không phải mất mạng** (25/11/2026, người dùng chốt): báo "Server lỗi (mã E-xxxx). Báo IT kèm mã này.", ping ngay (DB mất thì ping chuyển mất mạng); gửi lô chờ 10 giây; lỗi in khi mất mạng (agent chưa chạy / máy in không phản hồi) không báo đỏ: mỗi box đủ hàng chưa in được có 1 cảnh báo cam "Box N đủ hàng, chưa in được tem / Lý do: Mất kết nối server, agent … / Sẽ in khi có kết nối lại" (13/11/2026, người dùng chốt; lỗi gốc ở tooltip dòng trạng thái, log 1 lần / box + lỗi); đã biết mất mạng thì gửi lô không gọi server, chỉ in qua agent, có mạng lại mới gửi; `api.network` / `sync.fail` chỉ ghi log lần lỗi đầu / lỗi khác nội dung). Trạm lưu mẫu tem Box của
  phiên ở localStorage `toast.station.label:<nhóm>` (`label/offline`: ZPL đã điền biến cố định + giá trị đã xác nhận, còn biến package / system now;
  tải lại khi `template.version` (= Id-UpdatedAt) hoặc lần xác nhận đổi). Mất mạng: công nhân tự đổi máy in sang USB / TCP qua Node ở Menu → Máy in
  (người dùng chọn đổi máy in, không có máy dự phòng riêng; mất mạng thì Menu không hỏi PIN, chỉ có ô Máy in + **Box**). **Box chưa đồng bộ** (13/11/2026, người dùng cho toàn quyền):
  mất kết nối thì mỗi box đủ hàng thành bản ghi trạm giữ trong hàng chờ (`outbox.boxes`: boxNo, qty, endSeq, closedAt, printed; `keepBoxes`,
  `runModel`), `outbox.adj` = pcs thêm / bớt khi sửa. Menu → Box: box chưa đồng bộ (id âm) **đủ thao tác như bình thường** (đang quét, luôn hiện khi mất kết nối:
  Đóng box thiếu / Sửa số / Xoá; đã đóng: In lại tem (chưa in thì in ngay và ghi đã in) / Sửa số / Xoá) ngay trên máy (`qtyLocal` / `deleteLocal` / `closeLocal` / `reprintLocal`; xoá thì các box sau lùi 1 số, box đã in đổi số / sửa số thì tự in lại;
  đóng thiếu lấy thêm 1 số thứ tự ảo để có EndSeq mới); box đã đồng bộ khoá "cần kết nối server". Gửi khi có kết nối: có boxes / adj thì
  `scan` kèm **`boxes` + `openQty`** (`StationApiController.ScanBoxes`: đóng từng box đúng Qty theo thứ tự, Printed thì `CloseOfflineAsync` không in
  lại, chưa in thì in bù; box đang quét = OpenQty tuyệt đối; toSeq <= LastScanSeq thì bỏ cả lô, box EndSeq <= đã nhận bị bỏ → gửi lại không cộng đôi).
  Không có boxes / adj thì gửi như cũ (server chia theo quy cách); box đủ in qua agent, ngày giờ theo
  máy trạm (lệch > 5 phút cảnh báo, > 1 giờ không in), ghi `offline` vào hàng chờ (số box, giờ, máy, version, endSeq). Có mạng lại: lô kèm
  `offlineBoxes` → `PackageService.CloseOfflineAsync` đóng box theo giờ đó, không in lại, PrintTarget "In khi mất mạng (offline) · …", lệch số box /
  mẫu cũ thì thêm "⚠" (trạm hiện badge Cần kiểm tra). Máy in **Server TCP** khi mất kết nối server: trạm **tự in qua agent** (`/print`) tới đúng
  IP:port máy in đó (13/11/2026, người dùng chốt; không cần đổi cấu hình, máy trạm phải chạy agent; agent lỗi thì báo + thử lại 5 giây).
  **Log lỗi trạm** (11/11/2026, để debug máy công nhân): `station.js` `log(level, event, message, data)` → console `[Toast] …` + 300 dòng gần nhất
  ở localStorage `toast.station.log` (F12 gõ `toastLog()` / `toastLog.download()` / `toastLog.clear()`) + gửi về `/toast/api/client-log` (lô 50, khi có
  mạng / sau ping thành công) → `ClientLogService` ghi `{Toast:ClientLogDir, mặc định logs}/client-yyyyMMdd.log` (giữ 30 ngày, gitignore; IIS cần
  quyền ghi; tương đối = từ thư mục bản build, chuẩn hoá bằng GetFullPath. Server deploy mỗi lần 1 thư mục `C:\inetpub\wwwroot\SigmaToast\<ddMMyy-HHmm>\publish`
  → **mặc định Windows `C:\ProgramData\SigmaToast\logs`** (11/11/2026, cùng chỗ khoá Data Protection: app pool tự tạo được, không cần icacls,
  các bản deploy dùng chung; dev Linux `src/Toast.Web/logs`; `ClientLogDir` vẫn ghi đè được); không để trong wwwroot của app (bị tải được qua web); lỗi ghi file gần nhất hiện ở màn Log trạm; ghi lỗi thì `client-log` trả 503,
  trạm giữ log gửi lại ở lần ping sau. Server thật 11/11/2026 bị `Access denied` vì app pool không có quyền ghi trong `C:\inetpub\wwwroot` → cấp
  Modify cho `IIS AppPool\<pool>` vào thư mục log, nên dùng `..\\..\\logs` + quyền chỉ cho `SigmaToast\logs`). Ghi: lỗi JS / promise, mọi thông báo đỏ (alertError, notyf.error), API mất mạng / 5xx / HTTP lỗi, đổi trạng thái mạng, gửi lô lỗi /
  máy khác / phiên kết thúc, in qua agent / in khi mất mạng lỗi. Quét sai mã **không ghi log** (25/11/2026, người dùng chốt: chỉ báo "Mã sai." trên card).
  **Lỗi server** (25/11/2026): exception chưa bắt khi xử lý request (middleware trong `Program.cs`) → `ClientLogService.WriteServerError` ghi 1 dòng vào cùng file (Máy = `server`,
  sự kiện `server.error`, WO = query `wo`, nội dung `E-xxxx GET /path: Loại: câu lỗi gốc`, dữ liệu JSON có `exception` = stack trace từng dòng, tối đa 80) + header
  `X-Toast-Error: E-xxxx` (trạm ghi kèm vào `api.server` và hiện trên thông báo) → tìm mã ở màn Log trạm. Lỗi tác vụ nền (tự chốt ca) chưa ghi.
  Màn **Log trạm** `/admin/client-log` (`Features/ClientLogAdmin`, menu Vận hành, chỉ đọc file, không bảng DB): chọn ngày (mặc định ngày
  mới nhất có file), tối đa 5000 dòng mới nhất, lọc mức + tìm ở trình duyệt (ListTable, Tải lại = xoá lọc), bấm dòng xem chi tiết + JSON, Tải file.
  **Card Thông báo** (13/11/2026, thay khung đỏ đầu trang + toast; design người dùng chốt: claude.ai/artifact/T6dvVskEGj5yayDMJxTtY8): chỉ ở màn làm
  việc, **bên phải Box gần nhất** (col-xl-7 / 5, màn rộng cao bằng card box, tối thiểu 32rem, absolute trong cột). `notice(type, msg)` trong `station.js`: ô **mới nhất
  to** (nền đặc đỏ / xanh / cam theo loại, chữ 1,75rem, `×n` khi trùng liên tiếp) + danh sách **"Trước đó"** cuộn trong card; trống = "Chưa có thông
  báo"; danh sách chỉ giờ:phút, ô mới nhất có giây. Chỉ trong trang (không lưu, không nút xoá), tối đa 50. `alertError` và mọi `notyf.*` trên màn trạm đổ vào đây (đang mở modal thì thêm toast).
  **Thoát** (16/11/2026, người dùng chốt; VD hết ngày làm việc): nút góc phải card Lệnh sản xuất (cạnh tên WO; bỏ badge "Phiên #n · mã NV"), không PIN,
  không phím tắt, bấm 2 lần (lần 1 nút cam "Bấm lần nữa để thoát", 3 giây thì trở lại, con trỏ về ô quét để máy quét không bấm nhầm) → gửi hết pcs
  còn chờ (kể cả lẻ) → về ô nhập WO. **Không kết thúc phiên** (phiên Open, box dở giữ lại, mở lại WO = vào lại phiên; tự chốt theo ca). Mất kết nối server: khoá nút (mở WO mới cần server).
  **Bước nhập WO** (chưa vào màn làm việc): lỗi / cảnh báo hiện dòng đỏ dưới ô WO + viền đỏ (`woError`), gõ lại thì mất; rời phiên (máy khác giữ,
  phiên kết thúc) gọi `leaveRun()` trước rồi mới báo để lý do hiện ở dòng này. Hàng Lệnh sản xuất / tiến trình giữ nguyên.
  **Câu thông báo in tem** (13/11/2026, người dùng duyệt): 1 chỗ `printMsg` + `PRINT_HINT` trong `station.js`. Thông báo **nhiều dòng** (`\n`):
  dòng 1 = việc gì (to, đậm), mỗi ý 1 dòng `Nhãn: nội dung` (Lý do / Xử lý / Máy in / Mã; `lines()`, `noticeHtml()`), vì card hẹp; toast và dòng lỗi
  dưới ô WO nối các ý bằng " · " (`oneLine`). VD "Box 12 chưa in được tem / Lý do: … / Xử lý: …". `PRINT_HINT` = dòng Xử lý (người dùng sẽ bổ sung VD
  liên hệ trưởng line / bộ phận liên quan). Áp cho in tự động, in khi mất mạng, In lại (Menu → Box), In tem thủ công. Lý do vẫn là lỗi gốc (chuẩn hoá sau).
  **Mất kết nối server** (13/11/2026, người dùng chốt; server sau này lên cloud nên server sập / mạng hỏng đều phải làm tiếp được, không tải lại):
  dòng trạng thái `st-sync` (dưới thanh tiến trình, vẽ lại mỗi lần quét, không phải thông báo) dùng "Mất kết nối server. …" + "Không đóng tab, không tải
  lại trang." (server sập thì trang không mở lại được); box đủ mà không in được ghi cả khoảng "Box 4–7 (4 box)". Card: vừa mất ("Mất kết nối tới server
  Toast / Vẫn quét và in tem bình thường… / Xử lý: Không đóng tab…"), có lại ("Đã kết nối lại server"), mỗi box ghi nhận lên server sau khi có lại,
  mỗi box đủ mà chưa in được (chỉ còn khi chưa chọn máy in; `net.waitNoticedBox`). Chỉ mất Internet mà server + DB trong LAN: Toast không coi là mất
  kết nối (chỉ Viindoo lỗi khi mở WO mới). **Box gần nhất** hiện cả box đủ hàng ở máy này chưa đồng bộ (`localBoxes`, đầu bảng, cột # trống,
  nền cam, badge "Chưa đồng bộ", In tem "Đã in (mất kết nối)" / "Chưa in", tiêu đề đếm "n box chưa đồng bộ"; vẽ lại sau mỗi lần quét). Trình duyệt
  không gửi TCP thẳng tới máy in được: server tắt thì chỉ in được qua agent trên máy trạm (HTTP `/pstprnt` của Zebra là phương án phụ, chưa làm). Còn pcs / box chưa gửi (`outbox`) thì `beforeunload` bắt trình duyệt hỏi khi đóng tab / tải lại
  (Chrome / Edge chỉ hiện câu chung, không đặt chữ riêng được) **và gửi luôn hàng chờ lúc hộp hiện** (21/11/2026, người dùng chốt; `flush(true)` = fetch
  `keepalive`, cả box đủ hàng: Ở lại thì xử lý kết quả như thường; Rời đi thì lệnh vẫn tới server, Server TCP server tự in, in qua agent thì box ghi nhận
  nhưng chưa in → mở lại In lại ở Menu → Box; mất kết nối thì không gửi; đang có lượt gửi dở thì không gửi thêm, `pagehide` gửi nốt pcs lẻ **trừ khi đang có lượt gửi**). **Server nhận lô lần lượt theo WO** (25/11/2026,
  `StationApiController.ScanLocks`, khoá trong tiến trình): 2 lô trùng số thứ tự tới cùng lúc thì lô sau chờ lô trước lưu xong mới đọc `LastScanSeq` → không cộng đôi;
  chỉ đúng khi server 1 tiến trình (IIS mặc định, không web garden / nhiều server). SQLite (test) không tái hiện được lỗi cũ (ghi tuần tự).
  **Máy in** = modal "Cấu hình máy in" dùng chung với màn In tem (`Shared/_PrinterConfigModal.cshtml` + `js/shared/printer-config.js`,
  localStorage `toast.print.config`, cùng máy dùng chung 1 cấu hình): Server TCP / **HTTP trực tiếp** / TCP qua Node / USB qua Node, chọn danh sách hoặc IP tay.
  **HTTP trực tiếp** (17/11/2026, người dùng chốt, vị trí 2 sau Server TCP; mode `http`): trình duyệt `POST http://<IP>/pstprnt` (web server của
  Zebra, cổng 80, không dùng Port TCP; ZT610 đã thử bằng curl in được) với `mode: 'no-cors'` → không đọc được trả lời, chỉ biết đã gửi tới máy in
  ("không xác nhận được đã in"); không cần agent. Server trả việc in `/pstprnt` như chế độ Node (`printed.agent`). **Kiểm tra kết nối** có ở cả 4 phương thức
  (17/11/2026, không in tem): Server TCP = server mở / đóng TCP; HTTP = trình duyệt mở `http://<IP>/` (no-cors); TCP qua Node = agent `/health` + agent
  `/print` gửi `~HS` (hỏi trạng thái Zebra, không in; **chưa thử với agent / ZT610 thật**, chưa có mã nguồn agent, người dùng có ở `D:\work\agent-printer\bat`
  trên máy Windows); USB qua Node = agent `/usb-printers` có máy đang chọn. Ô trạng thái agent giữ nguyên (người dùng: tối ưu sau). Trang **https** thì Chrome / Edge chặn gửi sang http của máy in: mỗi máy trạm cho phép "Nội dung không an
  toàn" cho trang Toast (hoặc chính sách `InsecureContentAllowedForUrls`), chưa thử thực tế. **Server TCP khi mất kết nối server**: trạm gửi HTTP
  `/pstprnt` trước, không tới được máy in thì qua agent `/print` (`job.fallback`); HTTP quá 10 giây (`uncertain`) thì không qua agent, coi như đã in
  (tránh in đôi) + card cam "không rõ đã in, xem máy in, chưa ra thì In lại".
  Mọi API in của /toast nhận `printer` = cấu hình đó (`PrintTarget`, `PrinterLookup.ResolveAsync`). Qua Node: server điền biến, trả
  `printed.agent` (path /print | /print-usb + ZPL), trình duyệt gửi agent rồi `box/{id}/print-result`; box giữ PrintError "chưa nhận
  được kết quả" đến khi báo. `PrintTarget` (009) ghi mô tả máy in vào Toast_Package / Toast_SessionConfirm (không lưu id máy in, bỏ cột PrinterId ở 019).
  Giao diện tối giản, làm từng bước theo yêu cầu.
- **Nhân viên** (đọc Viindoo 05/11/2026): `hr.employee` không có field mã; mã SVN nằm ở **Thẻ** (`category_ids` →
  `hr.employee.category.name`, VD `SVN0902`). 160 nhân viên, 129 mã hợp lệ; thẻ sai dạng (`061`, `SVN 00892`, `2106072`, `HR Staff`) bỏ,
  `SVN 0886` bỏ dấu cách; mã trùng nhiều bản ghi (SVN0892 ×3, SVN0428 ×3, SVN0708 ×2) → bản ghi `__last_update` mới nhất, bằng nhau id nhỏ
  nhất. `work_phone` hầu hết là tổng đài `0225.366.8818`. `ViindooRpc.GetEmployeesAsync` + `Features/Station/EmployeeDirectory.cs`
  (RAM 1 giờ, lỗi → rỗng, thử lại sau 1 phút). Modal xác nhận: `SVN` cố định + ô chỉ nhập 4 số (không Select2,
  không gửi danh sách mã xuống trình duyệt); bấm Vào làm việc, server kiểm tra mã, không có thì "Nhân viên không tồn tại." + viền đỏ ô mã
  (`field: "employee"`; không đọc được danh sách Viindoo thì cho qua).
  `Toast_SessionConfirm.EmployeeName` / `EmployeePhone` (010_EmployeeInfo) lưu lúc xác nhận. Tên / điện thoại chỉ hiện ở màn admin (chưa làm).
- **Walter Inbox** `/walter-inbox` (30/11/2026, người dùng chốt; `Features/WalterInbox`, `js/walter-inbox/walter-inbox.js`, không cần đăng nhập): in tem **carton Flex**
  bằng tay (bản vẽ `Flex-WALTER INBOX-Carton label_20261118.pdf`). **Không** nhập KQSX, không ghi log dashboard, không dùng `Toast_Session`. Mã NV `SVN` + 4 số nhập 1 lần
  (sessionStorage `toast.walterInbox.employee`, kiểm như modal mở phiên). Mẫu tem = Loại `Carton` + Công đoạn `Walter Inbox` (`WalterInboxOptions`, mục `WalterInbox`
  appsettings, có mặc định). Card **Mẫu tem** liệt kê sẵn mọi mẫu đó (lọc theo mã): **WO không bắt buộc** (30/11/2026, người dùng chốt). Nhập WO → tự chọn mẫu
  `DefaultCode` = mã SP của WO (không có thì bỏ mẫu đang chọn + báo); chọn mẫu khác SP của WO thì cảnh báo vàng; nút X bỏ WO. Không WO: đọc Viindoo `product.product`
  theo `default_code` = mã của mẫu (`FindProductByCodeAsync`, thêm `x_custcode`), không dùng `Toast_Product`; đọc lỗi thì nhập tay. `api/context` {templateId, wo = woData}. Viindoo (đọc 30/11): WO NM/MO/06745 → SP 1875 `default_code` **`WHOH-750-11-001-015-03-500`** = Flex PN,
  `x_custcode` `750-11-001-015-03-500` (có `\n` thừa, Toast cắt) = Manufacture PN, `x_quantity_per_code` 2000 = QTY; PO đơn bán = "1" → **PO nhập tay**. Biến riêng dự án
  ở `label-variables.json` (`Project: "Walter Inbox"`: P_NUMBER = product_code, MFG_PN = customer_part_number, QTY = qty_per_code, còn lại manual).
  Màn (giao diện khoá giống POP, 03/12/2026): WO khoá, mẫu tem khoá, card 3 **PO · D/C (dd/mm/yyyy, flatpickr) · Lot Code · QTY / thùng · Số thùng / pallet**: có giá trị
  thì khoá, bấm ổ khoá để sửa, bấm ra ngoài tự khoá; card 4 Giá trị trên tem khoá hẳn (trừ biến không có nguồn: nhập tay + ổ khoá); Carton ID / Pallet ID / QR luôn tự sinh (bỏ sửa tay).
  **ID duy nhất theo ngày** (04/12/2026, người dùng chốt, nhánh `feature/walter-inbox-serial-id`; thay cách đánh số theo lệnh in PO 03/12: `Toast_LabelBatch` 023/024 **không dùng nữa**, bảng giữ
  nguyên): **Carton ID** `C-{DC}-{SEQ}` (VD `C-261204-0001`) = D/C của thùng · số thứ tự **trong ngày của D/C, chung mọi PO** (4 số, tối đa 9999 / ngày, D/C mới đếm lại từ 1; 04/12/2026 người dùng đổi từ 5 số); **Pallet ID** `P-{DC}-{SEQ}` = D/C
  **thùng đầu tiên của pallet** · số trong ngày (bộ đếm riêng). Không phụ thuộc PO / tổng thùng → tách lô, khách thêm số lượng, đổi QTY đều không ảnh hưởng; không nhập tổng pcs PO.
  Mẫu ID + `SeqDigits` (4) ở `WalterInboxOptions` (`{SEQ}` phải có đúng 1 lần, `{KEY}` khác = biến trên tem). **Lot Code = mã tuần WWYY của D/C** (04/12/2026, người dùng chốt; trước đó
  yyMM + số lô rồi nhập tự do, đều bỏ; `WalterInboxService.LotOf`): cách tính **giống POP** (`PopService.WeekCode`, Excel `WEEKNUM(ngày, 2)`: tuần bắt đầu thứ Hai, tuần 1 = tuần chứa 1/1, 01..54,
  VD D/C 261204 → `4926`, 261231 → `5326`, 270101 → `0127`), **khoá cứng** (không sửa tay, ô Lot chỉ đọc + "Tuần 49 năm 2026, theo D/C"; giá trị gửi lên / lưu trong mẫu bỏ qua, server tính lại).
  Lot = sản xuất, không phải lần xuất: nhiều mã cùng tuần trùng tên lot vẫn là lô riêng theo mã. Thùng in trước giữ lot cũ (`2612-001`, nhập tay). Mỗi thùng lưu lot của nó. Bảng **`Toast_LabelCounter`** (Project + Prefix, VD `C-261204-{SEQ}`, `Last`) = bộ đếm;
  **`Toast_LabelPallet`** (025_LabelPalletSerial: Pallet ID, PO, mã SP, Capacity = số thùng / pallet, Cartons = số thùng đang có, DateCode, ClosedAt / ClosedBy, Version); thùng
  = dòng `Toast_LabelPrintLog` có `LabelPalletId`. **Pallet**: mỗi PO + mã SP tối đa **1 pallet đang mở**; thùng in ra vào pallet đang mở tới khi đủ số thùng / pallet thì tự chốt
  (`ClosedBy` "Tự động: đủ thùng") và sang pallet mới (VD 24 / pallet: 24 thùng cùng Pallet ID, thùng 25 Pallet ID mới); nút **Pallet mới** (bấm 2 lần, `api/pallet/close`) chốt sớm
  pallet đang mở (chưa có thùng thì không chốt); đổi số thùng / pallet giữa chừng thì pallet đang mở đổi theo (không nhỏ hơn số thùng đang có). 2 PO cùng ngày = 2 pallet khác nhau,
  chung dãy số Carton / Pallet ID. PO đã in: nhập lại PO (hoặc mở WO đã in: `lastPo`) thì tự điền số thùng / pallet lần trước (`api/po`). **Chống trùng** (đã kiểm chứng bằng test in
  song song 12 lô / 2 PO, `WalterInboxTests`): cấp số trong 1 transaction, bộ đếm `Last` + pallet `Version` là concurrency token (máy lưu sau lỗi, đọc lại, thử lại tối đa 20 lần);
  DB chặn cuối bằng unique `(Project, CartonId)` có điều kiện (dòng gốc có pallet, **mọi trạng thái**), unique `(Project, PalletId)`, unique `(Project, Po, DefaultCode)` khi `ClosedAt` null;
  bước 1 lưu bộ đếm + chốt pallet cũ, bước 2 thêm pallet mới + thùng (không bao giờ 2 pallet mở cùng lúc). **QR** = JSON, khoá = **mã biến** trong mẫu (`P_NUMBER`, `MFG_PN`, `CARTON_ID`…; 04/12/2026 người dùng chốt quay lại, 03/12 từng dùng Label "Flex PN"), thứ tự theo tem. **1 lần In = n thùng** (≤ 200, Bản / thùng ≤ 10): ô **Số pcs lần in** có giá trị thì tự chia n = ⌈pcs / QTY⌉ thùng,
  **thùng cuối lẻ** (6400 / 2000 = 3 × 2000 + 1 × 400; 2100 = 2000 + 100), ô Số thùng khoá theo; trống thì in theo Số thùng (đủ QTY). Mỗi thùng 1 dòng log, gửi 1 lần n format
  (`PackageService.PrintManyAsync`, mỗi format `^PQ{bản}`). **ID đã cấp không cấp lại** (người dùng chốt theo đề xuất): Server TCP lỗi / agent, HTTP báo lỗi (`api/log/result` {ids}) → Error,
  Huỷ → Cancelled, ID bỏ (lịch sử giữ), trả chỗ trên pallet; pallet mới tạo trong lô lỗi thành trống thì bỏ (`ClosedBy` "trống") và **mở lại pallet trước** (đã tự chốt vì đủ, nay thiếu)
  để thùng sau lấp vào; pallet trống cùng D/C dùng tiếp, khác D/C thì tạo pallet mới. Lỗi nhập (D/C, Lot, QTY, thiếu biến…) kiểm **trước** khi cấp số → không mất số. **Tiến độ** (chỉ Server TCP,
  giống POP): đã in = n − số format còn trong bộ đệm `~HS`; Dừng / Chạy tiếp / Huỷ bấm 2 lần (`api/job/cancel` {ids}: `~PP`, chờ, đã in = n − format còn lại (**thùng đang in dở tính là đã in**),
  `~JA`, `~PS`) → **In nốt n thùng còn lại** (ID mới, đúng QTY các thùng chưa in, gồm thùng lẻ). **Chưa thử với máy Zebra thật.**
  **In lại** (Đã in gần đây, **không hỏi lý do**, cột `Reason` để trống): in đúng `Values` đã lưu (cùng Carton / Pallet ID) bằng mẫu hiện tại, ghi **dòng log mới** `ReprintOfId` (= dòng gốc,
  cùng `LabelPalletId`), không cấp số, không chiếm chỗ pallet; thùng in lỗi / huỷ không in lại được. Log trước 04/12 (lệnh in PO / đếm theo D/C, chỉ in thử) bỏ qua.
  **Màn admin** `/admin/walter-inbox` (`Features/WalterInboxAdmin`, `js/walter-inbox-admin`; menu nhóm riêng **"Walter Inbox · Flex" → Pallet · Truy xuất**, chỉ đọc trừ In lại): danh sách pallet
  (2000 mới nhất, đang mở trước: Pallet ID, PO, mã SP, lot, số thùng / sức chứa, pcs, người tạo, lần in gần nhất; tìm / lọc Đang mở / Đã chốt ở trình duyệt) · **Truy xuất** (ô trên cùng):
  thùng có Lot / Carton ID / Pallet ID / PO **chứa** chuỗi trên mọi PO (≤ 5000, phân trang `ListTable` 50 dòng / trang, sắp xếp cột; hơn thì CSV) → PO, pallet, lot, QTY; bấm Pallet ID mở pallet · chi tiết pallet (modal): theo Lot,
  bảng thùng (phân trang), thùng chưa in (ID bỏ) · **Xuất CSV** packing list (`api/csv?q=` kết quả truy xuất / `?id=` 1 pallet; UTF-8 BOM, chặn công thức Excel). Không sửa / huỷ thùng đã in (thùng hỏng = In lại).
  Cột **Bản đã in** (04/12/2026, người dùng chốt) = bản lần in gốc (đã in) + bản các lần in lại **đã in** (lỗi không tính), rê chuột: "Lần đầu 1 bản · In lại 2 lần (2 + 3 bản)" (`WalterInboxService.CopiesAsync`).
  **In lại ở admin** (04/12/2026): icon máy in ở bảng Truy xuất + bảng thùng của pallet → modal In lại (`GET api/log/{id}/reprint`: thông tin thùng, số bản đã in, hình tem = mẫu hiện tại + giá trị đã lưu,
  **cảnh báo vàng khi mẫu tem đã sửa sau lần in** (`TemplateVersion` khác): in lại theo bố cục mới; thùng lỗi / huỷ: báo ID đã bỏ, khoá nút; **Lịch sử in** = lần đầu + mọi lần in lại kể cả lỗi / chờ kết quả, cũ trước: loại, giờ, người in, số bản, máy in (`PrintTarget`), trạng thái + lỗi; in xong tự tải lại) · thẻ máy in + **Đổi cấu hình** = modal Cấu hình máy in dùng chung
  (4 phương thức, **lưu luôn** vào `toast.print.config`, chung với `/walter-inbox` trên cùng trình duyệt; người dùng chọn nhớ máy in) · Số bản 1–10 → `POST api/log/{id}/reprint` = `ReprintAsync(admin:)`:
  người in `EmployeeCode` "Admin", `EmployeeName` "Admin <tài khoản>", không hỏi lý do; HTTP / Node trình duyệt gửi rồi `api/log/result` (admin chỉ báo được dòng in lại, không làm bỏ ID thùng gốc).
  Modal chồng: mở từ chi tiết pallet thì ẩn chi tiết, đóng In lại thì mở lại (tải lại số bản). Nút In lại ở "Đã in gần đây" `/walter-inbox` vẫn giữ.
- **POP** `/pop` (01/12/2026, người dùng chốt; `Features/Pop`, `js/pop/pop.js`, clone Walter Inbox, không cần đăng nhập): in tem thùng POP bằng tay. Viindoo (đọc 01/12):
  nhóm `POP - F/G`, mỗi mã có biến thể `<mã> AP1 / AU1 / EMEA / Normal` (VD WO NM/MO/05891-003 = `F8W974btPNK AP1`), `x_custcode` / `x_quantity_per_code` trống
  → giá trị sản phẩm (Part Number, Description, Case Pack UPC, Unit UPC, CP QTY) **lưu trong mẫu**. Mẫu = mọi mẫu Công đoạn `POP` (`PopOptions`, mục `Pop`; không lọc Loại).
  WO không bắt buộc; mở WO thì chọn mẫu đúng mã, không có thì theo phần trước dấu cách (`F8W974btPNK AP1` → mẫu `F8W974btPNK`); không WO thì không đọc Viindoo.
  Người in nhập **PO** (chỉ số, ô có tiền tố P.O.#; mẫu ghi `P.O.#{PO}`) + **ngày** (mặc định hôm nay) → ô bên cạnh **mã tuần WWYY** `{WEEK_CODE}` (mẫu ghi `{WEEK_CODE}HP`):
  = Excel **`WEEKNUM(ngày, 2)`** (khách dùng hàm này, người dùng xác nhận 01/12/2026): tuần bắt đầu thứ Hai, tuần 1 = tuần chứa 1/1 (có thể vài ngày), không lấn năm
  → 01..54; VD 29/11/2026 → 4826, 30/11/2026 (thứ Hai) → 4926 (`PopService.WeekCode` = `weekCode` trong JS). Server kiểm PO toàn số ≤ 100, mã tuần 4 số tuần 01–54, mọi biến bắt buộc. Log `Toast_LabelPrintLog` Project `POP`,
  DateCode = mã tuần, Po, Qty = CP_QTY; bảng Đã in gần đây **chỉ xem** (bỏ nút In lại 02/12/2026; API `log/{id}/reprint` vẫn còn). Không KQSX / dashboard / phiên.
  **Khoá ô** (02/12/2026, người dùng chốt): card Giá trị trên tem luôn khoá (ổ khoá giữ giao diện, bấm không mở, sửa ở Quản trị → Mẫu tem); PO / Ngày sản xuất có ổ khoá:
  có giá trị thì khoá, bấm ổ khoá để sửa, bấm ra ngoài (focus rời ô + nút) / Enter ở PO / đóng lịch thì tự khoá; ô trống thì để mở. Ngày sản xuất hiện **dd/mm/yyyy**
  (flatpickr `altInput`, ô gốc giữ yyyy-mm-dd; `<input type="date">` hiện theo ngôn ngữ máy nên bỏ). **Mẫu tem khoá** (03/12/2026, người dùng chốt): chọn mẫu (bấm / mở WO) là khoá: ẩn ô tìm, chỉ hiện
  mẫu đó; nút ổ khoá ở đầu card 2 mở khoá → ô tìm + danh sách như cũ, chọn mẫu khác thì tự khoá lại. **WO khoá** (03/12/2026): mở WO được thì ô WO khoá (chỉ đọc, Mở / Bỏ WO tắt),
  ổ khoá cuối ô mở khoá để đổi / bỏ WO; bấm ra ngoài mà chưa mở WO mới thì khoá lại, ô trả về WO đang mở.
  **Số bản tối đa 200** (POP; Walter Inbox: 200 thùng × 10 bản / lần In, 03/12/2026). **POP in n bản = 1 format + `^PQn,0,1,Y`** (`ZplQuantity.Set` / `setQuantity` trong pop.js, sửa format cuối, bỏ `^PQ` cũ;
  cả lúc mất kết nối), không gửi lặp ZPL. **Tiến độ lô** (03/12/2026, người dùng chốt; **chỉ POP, chỉ Server TCP**: HTTP / agent không đọc được trả lời; máy in POP dùng riêng):
  sau khi gửi, trình duyệt hỏi `api/printer/status` mỗi giây (`ZebraStatus`: `~HS` 3 chuỗi, `TcpPrintService.QueryAsync(etxCount: 3)`) → "Đã in x / n" (= n − tem còn lại của lô),
  Tạm dừng / Hết giấy / Mở nắp / Hết ribbon; xong = 2 lần liền không còn tem / format và không dừng; 10 lần lỗi liền = "Không đọc được trạng thái". Nút Dừng (`~PP`) / Chạy tiếp (`~PS`)
  / Huỷ (bấm 2 lần; `api/log/{id}/cancel`: `~PP`, chờ 1,5 giây, `~HS` → đã in = n − còn lại (còn format chưa xử lý = 0, không còn gì = n), `~JA` xoá cả bộ đệm, `~PS`;
  log Status **Cancelled**, Copies = số đã in thật, PrintError "Huỷ: in x/n") → nút **In nốt n tem còn lại** (lần in mới, log mới) / Bỏ theo dõi. Đang theo dõi thì khoá nút In tem.
  **Chưa thử với máy Zebra thật** (số tem còn lại `~HS` trên ZT411 / ZT610). Icon mạng ở ngoài cùng bên phải thanh trên (sau ô mã NV).
  **In khi mất kết nối server** (02/12/2026, người dùng chốt; **chỉ POP**, Walter Inbox không làm vì Carton ID): icon mạng `#st-net` như trạm (`api/ping` = `Data/DbHealth.cs`
  dùng chung với trạm, 10 giây / mất 30 giây, kèm giờ server: lệch > 5 phút cảnh báo, > 1 giờ không in offline). Trình duyệt lưu **mọi mẫu POP** ở localStorage `toast.pop.offline`
  (`api/offline`, lúc mở trang + mỗi 5 phút + khi có kết nối lại): ZPL theo 300 / 600 dpi đã đổi DPI + điền giá trị trong mẫu + `^FXFIT` (chỉ còn `{PO}` / `{WEEK_CODE}`); mẫu thiếu
  giá trị thì `error`. Mất kết nối: danh sách mẫu / chọn mẫu lấy bản lưu, không xem trước, không mở WO, mã NV chỉ kiểm dạng; In tem = điền PO / mã tuần, lặp ZPL theo số bản,
  gửi như trạm (HTTP / Node theo cấu hình; Server TCP → `/pstprnt` rồi agent `/print`; HTTP quá giờ = "không rõ đã in", vẫn lưu). In được thì lưu hàng chờ `toast.pop.outbox`
  (không có id riêng, người dùng chốt), bảng Đã in gần đây hiện đầu bảng nền cam "Chưa đồng bộ"; có kết nối lại gửi `api/offline/sync` (≤ 100 / lần) → `Toast_LabelPrintLog`
  Printed, giờ in = giờ máy, PrintTarget "In khi mất mạng (offline) · máy in" (+ "⚠ in bằng mẫu tem cũ" / "không rõ đã in"); gửi lại không ghi đôi (bỏ dòng cùng mẫu + mã NV + giờ in
  đến giây). Đang in thì mất kết nối: báo không rõ đã in, không tự in lại. Còn hàng chờ / đang mất kết nối thì đóng tab bị hỏi. API 400 (deploy đổi mã chống giả mạo) lấy mã mới, gửi lại 1 lần.
  **Màn admin** `/admin/pop` (07/12/2026, người dùng chốt: giống `/admin/walter-inbox`, chỉ xem + In lại, không sửa / xoá, không CSV, không phân quyền; `Features/PopAdmin`, `js/pop-admin`,
  menu nhóm **"POP" → PO · Truy xuất**): danh sách **PO + mã SP** (thay pallet; ≤ 50.000 lần in mới nhất): **tem đã in** = `Copies` lần in gốc Printed + Cancelled (huỷ = số in thật),
  Pending / Error không tính (đếm riêng "lần lỗi / chờ"); **pcs** = tem × CP QTY (1 tem = 1 thùng); mã tuần, WO, in đầu / gần nhất; tem in lại đếm riêng, **không cộng sản lượng**;
  tìm / lọc (có lỗi / chờ, có in lại) ở trình duyệt, ô tổng theo dòng đang lọc · **Truy xuất**: lần in gốc có PO / mã tuần / mã SP / WO / mã NV chứa chuỗi (≤ 5000, phân trang 50) ·
  chi tiết PO (modal): tổng, theo mã tuần, bảng các lần in (kể cả lỗi / huỷ) · **In lại** (icon ở Truy xuất + chi tiết PO) = modal như Walter Inbox (hình tem mẫu hiện tại + giá trị đã lưu,
  cảnh báo mẫu đã sửa sau lần in, Lịch sử in, máy in dùng chung `toast.print.config`, Số bản 1–200): `PopService.ReprintAsync(admin:)` ghi **dòng log mới** `ReprintOfId`, người in "Admin" /
  "Admin <tài khoản>"; HTTP / Node báo kết quả `api/log/result` (chỉ dòng in lại đang chờ). In lại được cả lần in lỗi / huỷ. Nút In lại ở `/pop` (đang ẩn) vẫn không ghi log;
  "Đã in gần đây" ở `/pop` không hiện dòng in lại.
- **Trang chủ admin** `/admin` (27/11/2026, người dùng chốt; `Features/Home/DashboardService.cs`, `api/dashboard?date=yyyy-MM-dd&shift=<tên ca>`, `js/home/dashboard.js`, chỉ đọc):
  cùng cơ chế dashboard Twist SVN-Portal (`/Twist/Dashboard`, `TwistController.GetDashboardData`) nhưng **mọi dự án**, theo **ngày sản xuất** (`ShiftRules.ProductionDay`: từ Start
  ca sớm nhất của `Toast:Shifts` ngày D tới cùng giờ D+1, ca đêm qua 00:00 thuộc D; cấu hình ca lỗi / trống = 00:00–24:00) hoặc **1 ca** (= [Start, Start ca kế)). Không chọn ngày
  = ngày sản xuất đang chạy (06:00 sáng 28 vẫn là 27). Mỗi dòng = Operation của `ProductMapping` (product_id → Operation; không có mapping = dòng "Chưa có trong ProductMapping"):
  **Kế hoạch / Dashboard** = `SVN_Production_result_Viindoo` `Date_time = yyyyMMdd` của D, Target / Production Qty, Time1..5, **luôn cả ngày** (chọn ca thì không tính Log − Dash;
  chưa kiểm bảng này ghi ca đêm vào ngày nào, có Time6 không: `db/scripts/check_dashboard_shift.sql` chờ người dùng chạy) · **Log nhập** = `SVN_ProductionInputLogs` theo `date_finished`
  trong khung, **mọi status** (Twist chỉ lấy Not synchronized / Synchronized → bỏ sót log Toast) · **In tem** = box Toast đóng trong khung (pcs · box, box chưa in tô đỏ;
  **không đọc `SVN_PrintLogTwist`**, dự án Toast Pouch / Sling) · **KQSX Viindoo** = theo **phiên** có `StartedAt` trong khung, **không theo giờ đẩy** (người dùng: chốt ca / đẩy
  sáng hôm sau vẫn tính ngày làm): PushQty phiên Done / Checked + "chưa đẩy" = phiên Ended Pending / Off / Error / Mismatch (số phiên, pcs = box đã đóng của phiên). Phiên chưa
  đẩy mở lại hôm sau vẫn theo ngày mở phiên. Lệch: Log − Dash (chỉ dòng có log / Toast), In − Log (Toast; âm = box dở). Tiến độ = Dashboard / Kế hoạch, mốc màu như Twist.
  2 bảng ngoài đọc bằng SQL thô có `CAST` (không entity, không rõ kiểu cột), lỗi thì cảnh báo vàng, số Toast vẫn hiện; SQLite chạy thử có bảng giả (`DevSqlite.CreateSharedTables`).
  Lọc dự án / tìm / chỉ Toast / chỉ dòng lệch ở trình duyệt, ô tổng theo dòng đang lọc, tự tải lại 30 giây (tab ẩn thì thôi), nhớ dự án / chỉ Toast / tự tải lại ở localStorage
  `toast.admin.dashboard`. Test cố định ca bằng `factory.WithWebHostBuilder` + `ToastFactory.LoginAsync(app, page)`. **Chưa chạy với DB thật.**
- **Màn Log sản lượng** `/admin/production-log` (04/12/2026, người dùng chốt; `Features/ProductionLogAdmin`, `js/production-log`, menu Vận hành): xem **mọi dòng** `SVN_ProductionInputLogs`
  (Toast, Twist, Nhập KQSX SVN-Portal…) theo khoảng ngày `date_finished` (mặc định hôm nay, ≤ 2000 dòng mới nhất), tìm / lọc status ở trình duyệt, tổng qty; cột Box Toast (box giữ dòng: đang ghi / đã chốt).
  Sửa **product_qty + date_finished**, xoá (hỏi lại); không thêm. Dòng của box đang quét: lô quét kế tiếp Toast tính lại số (cảnh báo vàng); xoá thì bỏ id khỏi `InputLogId` / `InputLogPrevIds`
  của box. Dòng không phải Toast: cảnh báo (job đồng bộ Viindoo có thể đọc). Log server ai sửa / xoá dòng nào, cũ → mới. Dashboard chỉ tính lại ca hiện tại.
- **Màn Phiên làm việc** `/admin/session` (`Features/SessionAdmin`, menu Vận hành): nút **Kết thúc phiên** trong modal (phiên Open,
  `api/{id}/end`, EndedBy "Admin <tài khoản>", box dở giữ lại); cột **Inactive** (phiên Open: giờ hiện tại − max(UpdatedAt / ClosedAt /
  CreatedAt box mới nhất của lệnh, lần xác nhận cuối, StartedAt); ≥ 1 giờ tô vàng). Danh sách 500 phiên
  mới nhất + mọi phiên đang mở, tìm (WO / mã SP / mã hoặc tên NV) + lọc trạng thái ở trình duyệt; modal chi tiết: thông tin phiên, các lần
  xác nhận (mã NV, tên, **điện thoại đầy đủ**, máy in; bấm dòng xem giá trị tem + cảnh báo), box (đã đóng theo SessionId + box dở của WO
  khi phiên mở). Màn danh sách có lọc luôn có nút Tải lại = tải lại + xoá tìm / lọc (như Mẫu tem). Phân trang + sắp xếp
  dùng chung `wwwroot/js/shared/list-table.js` (`ListTable`) + `Shared/_ListFooter.cshtml` + class `.list-sort` (site.css): Đóng gói, Máy in,
  Phiên làm việc (Mẫu tem có bản riêng). Đóng gói tải 2000 box mới nhất, ô tìm gõ là tìm ở server.
  **Bấm 1 lần vào dòng** (`wwwroot/js/shared/row-click.js`, `ToastRowClick.button(tbody, nút)`): bấm dòng = bấm nút đó trong dòng, bôi đen /
  double-click thì không mở; nút ở cột thao tác **không tên** (bảng `table-bordered`) để Vimium bấm được. Xem: Tra cứu WO / sản phẩm, Phiên làm việc,
  Mẫu tem (Xem tem); Sửa: Máy in, Sản phẩm, Đóng gói.
- **Hệ thống làm cho Toast Pouch / Sling** (người dùng đính chính 06/11/2026; không phải Case): in tem **box** + **plate**. Đọc Viindoo
  06/11/2026: **1317 `FG-TRO-CE-0006-00` FG TG3 SLING** (x_quantity_per_code **30**) và **1341 `FG-TRO-CE-0007-00` FG TG3 POUCH** (**10**):
  tracking `none`, BoM `flexible` (271 / 274), không công đoạn, NVL đều `none` (Sling 5 dòng: 1,01 / 1,01 / 1,01 / 1,02 / Masterpack 0,033633;
  Pouch 3 dòng × 1,0), x_custcode trống. Lệnh mở: S00694 06384–06386 (Sling 100 / 200 / 300), 06387–06389 (Pouch 100 / 200 / 300).
  **Đã từng đẩy KQSX tự động**: 30/07–18/08/2026 ~300 lệnh done (nhóm 03815, 03976, 03977), mỗi lần đúng **1 box** (10 Pouch / 30 Sling),
  Administrator, cách ~13 phút → màn SVN-Portal **Tools → "Lệnh sản xuất" / "Lệnh sản xuất FG Pouch"** (`ToolsController.InputProductionResult`
  → ViidooDBServiceAPI `InputProductionByWorkOrderv2` ngay khi bấm, không ghi log). Sau 18/08 không còn (vài lệnh cuối Staff PD).
- **Sản phẩm Toast khác trên Viindoo** (đọc 05/11/2026): **Case 951 / 952** (FG-TRO-CE-0002/0003): tracking `none`, BoM `flexible`,
  không công đoạn, 7–9 NVL đều `none` (tỉ lệ / pcs: 1 cho hộp / insert / case / tem, Masterpack 0,2, Pallet 0,001, Corner 0,004, Pallet Insert 0,002),
  move NVL đa số `waiting` (chưa giữ hàng). Lệnh mở: 06229 (951, 10000), 06230 (952, 3000), 05143 (952, 2000), 05140-003 (952, 460).
  **Dock 924 / 1309 / 1312** (FG-TRO-CE-0001/0005/0004): tracking `serial`, NVL serial (WSS03-… assembly + charger REL10-…, 2 REL10 đã lưu trữ
  nhưng còn trong BoM 267 / 269), 924 có công đoạn; 370 lệnh 924 done mỗi lệnh 1 pcs (03252-3207…, Administrator) = đẩy theo serial.
  **WIP 925 / 1310 / 1313**: serial, BoM `warning`. `x_quantity_per_code` của cả 8 sản phẩm = 0. Toast quét barcode chung theo SKU nên
  chỉ Case đẩy được không cần serial. Toast tự ghi Viindoo (không qua ViidooDBServiceAPI), theo id lệnh.
- **Quét đủ SL lệnh thì chặn** (01/12/2026, người dùng chốt; 022_SessionWoQty): `Toast_Session.WoQty` = `product_qty` của lệnh, ghi lúc vào làm / vào lại phiên (phiên cũ null = không chặn
  tới khi vào lại). Giới hạn (`SessionService.LimitAsync`): max = WoQty, used = tổng pcs box của nhóm lệnh − số nhóm đã nhập Viindoo (= đúng số KQSX sẽ nhập cho lệnh này).
  Trạm (`woLimit()` trong `station.js`, gồm cả pcs chưa gửi, chạy cả khi mất kết nối): đủ thì lần quét không tính + card cam "Lệnh đã quét đủ n/n pcs" (pcs vừa đủ cũng báo).
  **Không tự đóng box thiếu, không in** (leader tự Đóng box thiếu ở Menu → Box). Server cắt lại phần vượt trong `scan` (cả lô `boxes` mất mạng): trả `dropped`, số thứ tự vẫn ghi
  đã nhận → phần thừa không vào box / dashboard / KQSX. Chưa có cách leader cho quét vượt (người dùng: chưa cần).
- **Nhập KQSX lên Viindoo** (09/11/2026, `Features/ProductionPush`, `ViindooRpc.Production.cs`, 013_ProductionPush): **3 chế độ `Toast:PushProduction`**
  trong appsettings (17/11/2026, người dùng chốt; `PushModes`): `"Off"` (mặc định, cả trống / sai) = kết thúc phiên ghi `Off` "Chưa nhập", không cho bấm Đẩy KQSX ·
  `"Manual"` = kết thúc phiên ghi `Pending` "Chờ đẩy", admin bấm **từng phiên** (không có nút đẩy hàng loạt) · `"Auto"` = nhập ngay khi kết thúc. Bản cũ
  `true` = Auto, `false` = Off. Nhóm lệnh không còn pcs chưa nhập (VD phiên không quét gì) thì kết thúc phiên ghi `Skipped` "Không có pcs chưa nhập" ở **mọi chế độ** (26/11/2026, người dùng chốt: không vào "Cần đẩy", không bị mở lại; không có nút xoá phiên). **Đổi chế độ không đẩy bù** phiên đã kết thúc (VD Off → Auto: phiên Chưa nhập cũ giữ nguyên, muốn thì bấm tay). Sửa file là
  app tự nhận. Màn Phiên làm việc hiện chế độ + lọc KQSX ("Cần đẩy" = Chưa nhập / Chờ đẩy / Lỗi / Lệch). Kết thúc phiên ở chế độ Auto → nhập theo **id lệnh**, số tính theo **nhóm lệnh** (20/11/2026, người dùng chốt
  cách B, không lưu số đã nhập trên box): tổng pcs **mọi box của nhóm** (`WoGroup`, **kể cả box đang dở**) − số nhóm **đã nhập** (`PushQty` các phiên Done /
  Checked, mỗi lệnh 1 lần; `ProductionPushService.PushedPcsAsync`), tối đa SL còn lại (thừa không nhập, ghi "Thừa n pcs"). VD 7 box × 10 + box dở 3 = nhập 73;
  box dở vẫn Open, sang lệnh sau quét đủ 10 → 80 − 73 = nhập 7. **Chặn sửa / xoá box** làm tổng pcs nhóm thấp hơn số đã nhập (trạm Menu → Box + màn
  Đóng gói, `EditGuardAsync`; tăng luôn được; chuyển số giữa các box được miễn tổng không tụt); lô mất mạng (`ScanBoxes`) chỉ bớt được phần nhóm còn dư.
  Nhóm có phiên **Lệch** của lệnh khác → không nhập (Error "có phiên #n bị Lệch"), tới khi admin bấm **Đã kiểm tra** ở phiên Lệch (màn Phiên làm việc,
  `api/{id}/checked`): đọc lại lệnh trên Viindoo (chỉ đọc), `PushStatus = Checked` "Đã kiểm tra", `PushQty` = số Viindoo đã sản xuất (Viindoo là số đúng),
  đổi tên lệnh / box theo Viindoo. Không cần SQL (dùng cột có sẵn).
  Gọi: write `qty_producing` + `move_raw_ids` quantity_done = số × `unit_factor` (tỉ lệ BoM, làm tròn lên theo `uom.rounding`, PCS 0,0001)
  → `button_mark_done` 1 lần với context `skip_consumption`, `skip_backorder`, `mo_ids_to_backorder` = [lệnh] khi còn thiếu ([] khi đủ);
  Viindoo vẫn trả wizard thì tạo + xác nhận như SVN-Portal cũ → đọc lại phải `done`. Lệnh huỷ: lỗi. Lệnh **đã done** khi nhập: không ghi, **đối chiếu** với PushDetail lần trước:
  `qty_produced` khớp + `date_finished` (UTC → giờ máy) lệch ≤ 2 phút so với **lần Toast gửi** `button_mark_done` (`PushDetail.lastSent`, kể cả
  lỗi; giữ qua các lần thử không gửi gì) **hoặc giờ kết thúc phiên** (`EndedAt`, không bị ghi đè; số = tổng pcs box đã đóng) → Done "xác nhận lại từ
  Viindoo" + đổi tên (phiên 06387 bị Lệch vì lần thử bằng bản cũ đã ghi đè PushDetail → thêm 2 bằng chứng này). Mismatch vẫn bấm Đẩy KQSX được (chỉ đối chiếu lại); không khớp → **Mismatch "Lệch"** (ghi người sửa cuối `write_uid`, giờ, số), Toast không tự xử lý. Kết quả
  `button_mark_done` khi tách backorder trên Viindoo thật = action mở lệnh mới (`res_model` mrp.production), không phải wizard (06387, 09/11/2026: -001 done 10, -002 90);
  tracking serial / lot, WO thử: không nhập. Thành công: phiên + box đã đóng đổi tên theo Viindoo (-001). Kết quả trên `Toast_Session`
  (PushStatus Done / Error / Off / Skipped / Mismatch / Checked, PushQty, PushedAt, PushMessage; `PushDetail` JSON lần nhập gần nhất kể cả lỗi:
  lệnh trước / sau, toastQty / pushQty / excess, backorder, tiêu hao từng NVL, các bước read / write / mark_done / wizard / verify + lỗi;
  không lưu danh sách box, người dùng chốt 09/11/2026, cần thì thêm sau; modal chi tiết phiên có phần "Chi tiết KQSX"); Off / Pending / Error / Mismatch có nút **Đẩy KQSX** ở admin (chế độ Manual / Auto).
  SVN-Portal cũ (`ViindooProductionService`) ghi quantity_done NVL = số thành phẩm (sai với Masterpack 0,033633). Đọc 06384 (09/11/2026):
  BoM 271 `flexible`, NVL `waiting` (chưa giữ hàng, tồn âm), không công đoạn. Lệnh thử người dùng tạo: **S00694** (06384–06386 Sling 100 / 200 /
  300, 06387–06389 Pouch 100 / 200 / 300) — chỉ người dùng tự bật / bấm; Claude không tự ghi Viindoo.
- **Màn Cài đặt** `/admin/settings` (17/11/2026, `Features/Settings`, menu Vận hành; người dùng chốt): sửa **thẳng `appsettings.json`** trong
  thư mục app (không bảng DB, không file riêng; `Toast:SettingsFile` đổi file, chỉ để test). Tab: Vận hành trạm (chế độ KQSX, ghi log dashboard, bắt buộc
  PIN, **PIN leader** (ô mật khẩu, trống = giữ; tắt Bắt buộc PIN thì khoá ô), gửi lô, **Ca làm việc** (bảng Tên · Bắt đầu · Kết thúc · Chốt phiên lúc, ô chọn giờ 24h (flatpickr, gõ tay được; không dùng `<input type="time">` vì hiện 12h theo máy),
  thêm / xoá dòng, lỗi / cảnh báo / giải thích từ server; lỗi thì không lưu; lưu thì xoá khoá cũ `AutoEndInactiveHours`)) · **Tài khoản admin** (thêm / sửa / xoá, mật khẩu không tải xuống, trống = giữ;
  không xoá / đổi tên tài khoản đang đăng nhập, ≥ 1 tài khoản) · Mẫu tem (`LabelTemplateOptions` Types / Operations / Sizes, ≤ 1 mặc định) · Dự án Viindoo
  (`ViindooProjects:Projects`) · WO thử (`Toast:TestWo`, khoá khác trong TestWo giữ nguyên). 1 nút Lưu cho mọi tab. Chỉ ghi các mục đó, còn lại giữ nguyên;
  **comment `//` trong file mất** khi lưu (người dùng chấp nhận, giải thích chuyển lên trang). Trước khi ghi sao lưu `appsettings.json.bak-yyyyMMdd-HHmmss`
  (giữ 5, gitignore); không đổi gì thì không ghi. Log server ghi ai sửa mục nào (không ghi giá trị). Mục bị nguồn đứng sau đè (appsettings.Production.json,
  user-secrets, biến môi trường) → cảnh báo vàng "sửa ở đây không có tác dụng" (kèm giá trị đang dùng, trừ PIN). App nhận ngay (IOptionsMonitor); /toast
  đang mở phải tải lại. Server: app pool cần quyền Modify trên thư mục deploy (ghi file + bản sao lưu); deploy thư mục mới thì chép lại appsettings.json.
- **Menu → In tem** ở trạm (09/11/2026, `Features/Station/StationLabelService.cs`, API `label/wo` · `label/templates` · `label/context` ·
  `label/preview` · `label/print`, thay In thủ công): **giống phần 1, 2 của màn In tem admin** (người dùng chốt). 1. WO (không bắt buộc, chỉ
  để điền dữ liệu): Tìm → thông tin WO + nhãn trong / ngoài phiên; phần 2 chỉ hiện **mẫu tem của sản phẩm** (tự chọn mẫu đang làm / Box / đầu),
  nút "Tìm mẫu khác" mở ô tìm; X = bỏ WO. Không có WO: chỉ hiện **kết quả tìm theo mã** (tối đa 50, ô trống không trả gì, không liệt kê hết).
  3. Bảng Biến · Giá trị · Lấy từ. Trong phiên: mở modal tự tìm WO đang làm, giá trị theo WO = lần xác nhận mới nhất của phiên; ngoài phiên đọc
  mới Viindoo (cả lệnh đã xong / huỷ). Mẫu Plate / Carton: QTY = box / plate × pcs / box (`spec`). Biến không có nguồn nhập tay. Giá trị **khoá sẵn** (chỉ đọc), bấm ổ khoá
  cuối dòng để mở sửa (11/11/2026; biến bắt buộc đang trống mở sẵn; đổi WO / mẫu thì khoá lại), ô gõ tay giữ khi đổi mẫu / WO, thiếu thì không in. **4. Gửi lệnh in** (19/11/2026, giống card 5 màn In tem admin) nằm dưới khung xem tem (cột dính):
  thẻ máy in + **Đổi cấu hình** (đóng modal In tem, mở modal máy in ở chế độ `pick`, xong mở lại giữ nguyên dữ liệu) + Số bản + nút In tem to;
  mở modal = máy in của trạm; đổi ở đây là **máy in tạm chỉ cho modal đó** (người dùng chốt: in tay đổi máy rồi quên đổi lại là nguy hiểm), không ghi
  `toast.print.config`, mở lại từ Menu thì về máy của trạm (giao diện phần 4 không ghi chú gì thêm, người dùng chốt); bỏ footer, ẩn Tải PNG (`ZplPreviewShowDownload`). Không chọn box (in lại box ở Menu → Box). Chưa lưu lịch sử in.
- Yêu cầu đã nêu: mở lệnh có modal checklist
  xác nhận giá trị và lưu log; đẩy kết quả lên Viindoo lúc **kết thúc phiên** (04/11/2026 thay cho "gom theo ca"), không theo từng box.
