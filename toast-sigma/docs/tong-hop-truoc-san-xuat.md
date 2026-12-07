# Tổng hợp thông tin để lập checklist trước khi chạy sản xuất (Toast Pouch / Sling)

Tài liệu này là **dữ liệu đầu vào** cho việc lập checklist kiểm tra trước khi đưa hệ thống Toast vào sản xuất thật.
Mục tiêu checklist: trước ca sản xuất đầu tiên, xác nhận mọi cấu hình, dữ liệu, thiết bị, con người đã đúng và đủ,
để quét → in tem → ghi dashboard → nhập KQSX Viindoo chạy hợp lệ, không sai số.

Thông tin tổng hợp ngày 26/11/2026 từ code repo `toast-sigma` (HEAD e9516d8), các SP trong DB `svn_pentaho`,
code SVN-Portal / Sigma-Dashboard và kết quả các câu SQL kiểm tra người dùng đã chạy.

## Gợi ý cho người lập checklist

- Mỗi mục nên có: **việc cần kiểm tra · cách kiểm tra (màn hình / câu SQL / thao tác) · tiêu chí đạt · người chịu trách nhiệm · khi nào kiểm (1 lần trước go-live / mỗi ngày / mỗi ca)**.
- Chia nhóm: (A) Server & triển khai · (B) Cơ sở dữ liệu · (C) Dữ liệu Viindoo · (D) Dữ liệu Toast (sản phẩm, mẫu tem, máy in) ·
  (E) Máy trạm & máy in · (F) Dashboard · (G) Nhập KQSX Viindoo · (H) Con người & quy trình · (I) Chạy thử · (J) Việc còn mở.
- Ràng buộc khi kiểm tra: **không ghi gì lên Viindoo** khi thử (chỉ đọc); SQL chỉ chạy các script **chỉ đọc** trong `db/scripts/check_*.sql`;
  script thay đổi DB do người có quyền chạy (DBeaver, Alt+X với script có `GO`, Cmd+Enter từng câu với script không `GO`).

---

## 1. Bối cảnh hệ thống

- **Toast** (ASP.NET Core 8, IIS) thay màn Twist cũ: công nhân nhập WO → xác nhận thông tin (modal) → quét barcode pcs → đủ số lượng
  thì tự đóng box và in tem box → kết thúc phiên (tự chốt theo ca) thì nhập KQSX lên Viindoo.
- Đường dẫn: `/toast` = màn trạm (công nhân, không đăng nhập); `/admin/...` = quản trị (đăng nhập).
- Sản phẩm chạy đợt đầu (Toast = client "Trio"):

| Product ID Viindoo | Default code | Tên | Pcs / box (`x_quantity_per_code`) | SKU khách | Model | Operation dashboard |
|---|---|---|---|---|---|---|
| 1317 | FG-TRO-CE-0006-00 | FG TG3 SLING | 30 | HW0169 | TGS300 | TG3PU-FG-TRO-CE-0006-00 |
| 1341 | FG-TRO-CE-0007-00 | FG TG3 POUCH | 10 | HW0151 | TGP300 | TG3PU-FG-TRO-CE-0007-00 |

  Cả 2: tracking `none`, BoM `flexible` (Sling 271, Pouch 274), không công đoạn, `x_custcode` trên Viindoo **trống**.
- Mã quét pcs của Pouch / Sling = **Lot ID** của đơn bán (barcode in trên pcs đúng chuỗi Lot), không phải barcode cố định.
- Quy tắc Lot ID: đợt thử `EVT` / `DVT` / `PVT`; hàng MP dạng `XXXX-X-XXXX` = `<Mfg Lot 0001>-<Rework 0/1>-<MMYY>` (VD `0001-0-0626`).
- Dashboard: Toast ghi `SVN_ProductionInputLogs` (1 dòng theo box, số pcs đúng như đã quét, kể cả box dở) → SP
  `SVN_Sync_Production_By_Hour_1s` cộng vào `SVN_Production_result_Viindoo` → Sigma-Dashboard hiển thị.

---

## 2. (A) Server & triển khai

- Deploy mỗi lần 1 thư mục `C:\inetpub\wwwroot\SigmaToast\<ddMMyy-HHmm>\publish`.
- **`appsettings.Production.json`** trên server (không commit): chuỗi kết nối SQL Server `ConnectionStrings:Toast`, mật khẩu Viindoo
  (`Viindoo:Password`), mật khẩu admin. Không được có `ConnectionStrings:ToastSqlite` (có thì app chạy SQLite thay vì SQL Server).
- **IIS phải chạy liên tục** (tự chốt phiên theo ca là tác vụ nền): app pool **Start Mode = AlwaysRunning**, **Idle Time-out = 0**,
  site **Preload Enabled = True**, đã cài **Application Initialization**. Không có thì app tắt khi không ai truy cập → không tự chốt ca,
  không đẩy KQSX. (Chưa xác nhận trên server.)
- **1 tiến trình** duy nhất: app pool không bật web garden (Maximum Worker Processes = 1), không chạy nhiều server cùng DB
  (khoá chống cộng đôi lô quét nằm trong RAM của tiến trình).
- Thư mục dùng chung (Windows): `C:\ProgramData\SigmaToast\DataProtection-Keys` (khoá chống giả mạo form / cookie admin) và
  `C:\ProgramData\SigmaToast\logs` (log trạm + lỗi server). App pool phải ghi được (thường tự tạo được).
- App pool cần quyền **Modify** trên thư mục deploy nếu dùng màn Cài đặt (ghi `appsettings.json` + bản sao lưu).
- Màn trạm `/toast` cuối trang có dòng phiên bản `@IT-TEAM · ver 1.0.0 · <giờ build> · <mã commit>` → dùng để xác nhận đúng bản đã deploy.
- Kiểm tra sau deploy: mở `/toast` (icon mạng xanh), `/admin` đăng nhập được, màn **Log trạm** `/admin/client-log` không báo lỗi ghi file.

### Cấu hình `Toast:*` cần chốt giá trị cho server thật

| Khoá | Ý nghĩa | Giá trị khuyến nghị / cần chốt |
|---|---|---|
| `Toast:TimeZone` | Múi giờ của Toast (mặc định `Asia/Ho_Chi_Minh`) | Để trống hoặc `Asia/Ho_Chi_Minh` / `SE Asia Standard Time` |
| `Toast:PushProduction` | `Off` / `Manual` / `Auto`: nhập KQSX Viindoo khi kết thúc phiên | Chốt chế độ (Auto = tự nhập) |
| `Toast:WriteDashboardLog` | Ghi `SVN_ProductionInputLogs` cho dashboard | **true** trên server |
| `Toast:RequireLeaderPin` / `Toast:LeaderPin` | Khoá Menu F2 bằng PIN leader | true + PIN đã báo leader |
| `Toast:Shifts` | Ca làm + giờ tự chốt phiên | Đang để: Ngày 07:30–18:30 chốt 06:00 hôm sau; Đêm 19:30–08:00 chốt 18:00 hôm sau |
| `Toast:ScanSyncEvery` / `ScanSyncIdleSeconds` | Gửi lô quét mỗi n pcs / sau n giây ngừng quét | 5 / 30 (đang dùng) |
| `Toast:TestWo` | WO thử `NM/MO/991144`, sản phẩm thử 9999 | Giữ để chạy thử, không ghi dashboard |

- Máy **dev** đang nối DB công ty với `PushProduction = Auto`, `WriteDashboardLog = true`, `RequireLeaderPin = false` → trước go-live
  **tắt** `WriteDashboardLog` và `PushProduction` trên máy dev (không thì dữ liệu thử lẫn vào dashboard / Viindoo).

---

## 3. (B) Cơ sở dữ liệu `svn_pentaho`

- Đã chạy đủ script `db/scripts/001` → `019` (bảng `Toast_*`, lịch sử ở `Toast__EFMigrationsHistory`).
  - `018_PackageInputLogs.sql`: thiếu thì lỗi `Invalid column name 'InputLogConfirmId' / 'InputLogPrevIds'` (đã gặp, đã chạy).
  - `019_DropPrinterId.sql`: chạy **sau** khi deploy code mới (code cũ còn dùng cột `PrinterId`).
- Kiểm tra: `SELECT MigrationId FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ORDER BY MigrationId;` → dòng cuối `..._DropPrinterId`.
- Bảng `SVN_ProductionInputLogs`: không có trigger, cột Toast ghi đều cho phép NULL (đã kiểm bằng `check_dashboard.sql` câu 4, 5).
- **Dữ liệu thử còn sót**: 19 dòng log Toast mồ côi (status `Toast`, WO thử S00694 `NM/MO/06386`–`06389`, ngày 06–13/11) → cần xoá
  trước go-live (chưa viết script xoá; `check_dashboard.sql` câu 7 liệt kê). Box / phiên thử trong `Toast_Package` / `Toast_Session` cũng nên dọn.

---

## 4. (C) Dữ liệu Viindoo (chỉ đọc, kiểm tra qua màn Tra cứu của Toast)

- WO đang mở (không done / cancel), đúng sản phẩm. Màn trạm tìm WO đúng tên; tên gốc đã tách backorder thì tự lấy lệnh đang mở mới nhất của nhóm.
- WO có **BoM** (`bom_id`), đủ NVL (NVL đang `waiting` / tồn âm vẫn nhập KQSX được vì `skip_consumption`).
- `x_quantity_per_code` của sản phẩm **> 0 và bằng Pcs / box** ở màn Sản phẩm Toast (lệch là chặn mở phiên).
- **Đơn bán** (WO `origin` → `sale.order`): `x_ERP_PO`, `x_LotID` là chuỗi nối dấu phẩy, **đơn n dòng phải có đúng n PO và n Lot**
  (thiếu thì trường đó để trống). Sản phẩm quét theo Lot mà không xác định được Lot → **chặn mở phiên**.
  Kiểm tra ở màn `/admin/sale-order` (nhập `S00xxx`): PO / Lot từng dòng, nhóm WO ghép đúng dòng.
- Leader có thể **sửa PO / Lot** trong modal mở phiên (cần PIN) nếu đơn bán sai; giá trị sửa in lên tem.
- Nhân viên: mã `SVNxxxx` lấy từ **Thẻ** (`category_ids`) của `hr.employee`. Công nhân chưa có thẻ đúng dạng → "Nhân viên không tồn tại".
- Lệnh thử đã tạo: S00694 (06384–06386 Sling 100/200/300, 06387–06389 Pouch 100/200/300) — không dùng cho sản xuất thật.

---

## 5. (D) Dữ liệu trong Toast (màn admin)

### Sản phẩm (`/admin/product`)
- Có dòng cho **1317** và **1341**: Product ID, Default code, **Pcs / box** (30 / 10, điền từ Viindoo), **Mã quét pcs = Lot ID**.

### Mẫu tem Box (`/admin/label-template`)
- Mỗi sản phẩm **1 mẫu tem Box** theo default code (`FG-TRO-CE-0006-00`, `FG-TRO-CE-0007-00`), loại Box.
- **DPI 300** (chuẩn). Mẫu 600 vẫn in được trên máy 300 nhưng chỉ gần đúng → nên đưa về 300.
- Biến: `{P_NUMBER}` (SKU khách HW0169 / HW0151; Viindoo trống → **phải điền sẵn trong mẫu**), `{PO}`, `{LOT_ID}` (đơn bán),
  `{QTY}` (= Pcs / box), `{MODEL}` (TGS300 / TGP300), `{PART}` (mô tả tiếng Anh), `{DESC}` (mô tả tiếng Pháp) — các biến tự điền trong mẫu
  phải có giá trị; biến bắt buộc còn trống thì **trạm chặn quét**.
- Mẫu tem Toast người dùng gửi 03/11 có mã vạch PO **ghi cứng** `>:PO>5123456` → kiểm tra đã đổi sang biến `{PO}`.
- Barcode cần căn giữa đánh dấu `^FXFIT`; dùng nút **Chuẩn hoá** nếu ZPL xuất từ ZebraDesigner.
- Xem trước tem với WO thật ở `/toastv2?wo=...` (chỉ xem): bảng biến không còn dòng **THIẾU**.
- Khoá mẫu (Lock) sau khi duyệt để không bị sửa nhầm.

### Máy in (`/admin/printer`)
- Máy in Zebra (VD `ZT610_TOAST_LINE_1`) có trong danh sách: IP, port 9100, **DPI đúng với máy** (300 / 600), Đang dùng.
- Nút **Kiểm tra kết nối** thành công từ server.
- Máy không dùng nữa: Ngừng dùng hoặc xoá (từ 019 xoá được cả máy đã in box).

---

## 6. (E) Máy trạm & máy in tại line

- Trình duyệt Chrome / Edge mới, mở `http://<server>/toast`; **1 WO chỉ mở ở 1 tab trên 1 máy**.
- **Giờ máy trạm đúng giờ VN** (in khi mất mạng lấy giờ máy trạm; lệch > 5 phút cảnh báo, > 1 giờ không in).
- Máy quét barcode gửi **Enter** sau mã; thử quét Lot trên pcs thật khớp Lot của đơn (không phân biệt hoa / thường).
- **Cấu hình máy in** của trạm (Menu F2 → Máy in, lưu ở trình duyệt từng máy): chọn **Server TCP** + máy trong danh sách (khuyến nghị);
  phương án khác: HTTP trực tiếp (`/pstprnt`), TCP / USB qua Node.
- **Agent in** `http://localhost:8021` trên PC trạm (cần cho USB / TCP qua Node và để in khi mất kết nối server) → kiểm `/health`.
- In thử 1 tem box: đúng kích thước, chữ / barcode rõ, quét lại được barcode PO / Lot / SKU.
- Số bản tem mỗi box (nút − / + trên thanh trên) mặc định 1, mỗi lần vào làm về 1.
- Trang chạy https thì Chrome chặn gửi sang http của máy in (chế độ HTTP trực tiếp) — chưa thử.

---

## 7. (F) Dashboard (Sigma-Dashboard `/dashboard`, menu **TG3PU**)

Card của 1 Operation hiện khi: có trong OperInfo + có Daily Target + có Hourly Target (Time khác 0). Số thực tế = dòng `Production Qty`.

### Cấu hình (1 lần)
- `ProductMapping`: 1317 → `TG3PU-FG-TRO-CE-0006-00`, 1341 → `TG3PU-FG-TRO-CE-0007-00`, **mỗi sản phẩm đúng 1 dòng** (2 dòng = cộng 2 lần).
- `SVN_AppSetting` key `OperInfo`: có 2 Operation trên, `MasterOperation = "TG3PU"`, `WCName = "FG"` (đã có).
- `SVN_AppSetting` key `MasterOperList`: có mục `TG3PU` (đã có; không chia line).
- `SVN_AppSetting` key `SectionConfig`: `AddHours` = 0 với company SVN (Toast ghi giờ VN) (đã kiểm).
- **SP `SVN_Sync_Production_By_Hour_1s`** (đọc log): bước 5 phải nhận 2 Operation TG3PU-FG.
  Bản đã sửa dùng `LIKE 'TG3PU%'` → **quá rộng**: ghi đè 0 cho cả `TG3PU-WSS03-00451/00453/00462` (bán thành phẩm, số lấy từ Viindoo).
  Cần đổi thành `LIKE 'TG3PU-FG%'` hoặc `IN ('TG3PU-FG-TRO-CE-0006-00','TG3PU-FG-TRO-CE-0007-00')`.
- **SP `SVN_Sync_Production_By_Hour`** (đọc Viindoo): **chưa sửa** → phải thêm `AND V.Operation NOT LIKE 'TG3PU-FG%'` (cùng mẫu với `_1s`),
  không thì 2 SP thay nhau ghi đè số (Twist hiện đang bị đúng lỗi này).
- **Có tác vụ gọi `_1s` định kỳ** (SQL Agent job 1–5 phút). Hiện SP chỉ chạy khi có người mở màn biểu đồ SVN-Portal → không ai mở thì
  dashboard đứng số. `check_sync_sp.sql` câu 2 liệt kê job đang gọi 2 SP (cần quyền đọc `msdb`).
- Ngừng nhập Pouch / Sling ở các màn SVN-Portal cũ (**Nhập kết quả sản xuất** `/Production`, **Tools → Lệnh sản xuất / Lệnh sản xuất FG Pouch**)
  → tránh cộng đôi log / nhập đôi KQSX.

### Mỗi ngày, mỗi ca, mỗi Operation (Sigma-Dashboard)
Thứ tự bắt buộc, chỉ nhập được từ hôm nay trở đi:
1. **Daily Target** (`/DailyTarget`): Operation, Date_time `yyyyMMdd`, Shift `day`/`night`, Daily_plan (pcs / ca), UPH, UPPH, Labor, Defect %, Workingtime.
2. **Hourly Target**, Type_value **Target**: Time1..Time5 = pcs mục tiêu từng khung; **tổng Time1..Time6 = Daily_plan** (nhập tay bị chặn nếu lệch,
   import Excel không kiểm); Time6 = 0; WC = `FG`; Achieve trống; Line trống. Lưu sẽ tự tạo dòng `Production Qty` + `NG_Qty` = 0
   (thiếu dòng `Production Qty` thì SP không có chỗ ghi số).
3. **Hourly Target**, Type_value **Man Q'ty**: Time1..5 = số người từng khung (dùng tính UPPH), WC = `FG`, **Line = số line** (VD `1`).

Khung giờ Time1..5: ngày 08:00–10:10 · 10:10–12:30 · 12:30–15:10 · 15:10–18:00 · 18:00–20:00; đêm 20:00–22:00 · 22:10–23:30 ·
00:30–03:00 · 03:10–05:30 · 06:00–08:00. **Khoảng hở ca đêm** (22:00–22:10, 23:30–00:30, 03:00–03:10, 05:30–06:00) không được tính
(lỗi sẵn của SP, áp mọi dự án). Ca của SP tính theo giờ máy DB: ngày 08–20, đêm 20–08 (khác giờ ca trong `Toast:Shifts`, không ảnh hưởng số).

### Script kiểm tra (chỉ đọc)
- `db/scripts/check_dashboard.sql`: sản phẩm Toast ↔ ProductMapping, target hôm nay, SectionConfig, trigger / cột bảng log, log 2 ngày, log mồ côi.
- `db/scripts/check_sync_sp.sql`: Operation TG3PU và nguồn số (log / lệnh done 30 ngày), job gọi SP.
- `db/scripts/check_tg3pu_rename.sql`, `check_tg3pu_rename_2.sql`: dữ liệu tên cũ / mới (đã chạy; quyết định **giữ tên TG3PU**).
  Tên `Toast-FG-TRO-CE-0006/0007-00` đã dùng 02–04/2026, TG3PU-FG đến 18/08/2026, không trùng ngày; tên TG3PU còn ở
  `SVN_Defect_Record` (10), `SVN_Downtime_Info` (27), `SVN_daily_target` (30), `SVN_production_summary` (4).

---

## 8. (G) Nhập KQSX Viindoo

- Theo `Toast:PushProduction`: **Auto** = nhập ngay khi kết thúc phiên (tự chốt ca / admin bấm Kết thúc); **Manual** = admin bấm Đẩy KQSX
  từng phiên ở `/admin/session`; **Off** = không nhập. Đổi chế độ không đẩy bù phiên cũ.
- Số nhập = tổng pcs mọi box của nhóm lệnh (kể cả box dở) − số đã nhập, tối đa SL còn lại của lệnh (thừa ghi "Thừa n pcs").
  Viindoo tách backorder (`-001` done, phần còn lại sang lệnh mới), Toast đổi tên phiên / box theo.
- Sau khi nhập: chặn sửa / xoá box làm tổng pcs nhóm thấp hơn số đã nhập.
- Trạng thái phiên: Done / Error / Mismatch (Lệch) / Pending / Off / Checked. **Lệch** → admin kiểm tra Viindoo rồi bấm **Đã kiểm tra**;
  nhóm có phiên Lệch thì lệnh sau không nhập được tới khi xử lý.
- Viindoo không bị cộng đôi trên dashboard vì SP Viindoo bỏ qua 2 Operation TG3PU-FG (sau khi sửa SP như mục 7).

---

## 9. (H) Con người & quy trình tại line

- **Leader**: biết PIN (Menu F2: Máy in, In tem, Box → In lại / Đóng box thiếu / Sửa số pcs / Xoá); biết sửa PO / Lot trong modal mở phiên.
- **Công nhân**: nhập WO → kiểm modal (Lệnh SX, Ca, BoM, Sản phẩm, Pcs / box, Mã quét pcs, PO, Lot ID, Mẫu tem Box, Máy in đều ✓) →
  nhập 4 số mã NV (`SVN` cố định) → Vào làm việc → quét. "Mã sai." = không tính, quét tiếp.
- **Thoát** (bấm 2 lần) khi hết ngày: không kết thúc phiên, box dở giữ lại; phiên tự chốt theo ca.
- **Mất kết nối server**: không đóng tab, không tải lại trang; vẫn quét / in qua agent; có mạng lại tự gửi. Box có badge **Cần kiểm tra**
  (lệch số box / mẫu cũ khi in mất mạng) → leader in lại tem.
- **Lỗi server**: thông báo "Server lỗi (mã E-xxxx). Báo IT kèm mã này." → IT tìm mã ở màn **Log trạm**.
- **Admin**: theo dõi `/admin/session` (phiên Open, cột Inactive, KQSX), `/admin/package` (box, log dashboard), Log trạm.
- Người nhập Daily / Hourly Target mỗi ca (chưa chốt ai).

---

## 10. (I) Chạy thử trước khi chạy thật

1. WO thử `NM/MO/991144` (+ `01`..`10` cho các trường hợp PO / Lot) với sản phẩm thử 9999 có mẫu tem Box: quét, in, Menu → Box, Thoát / vào lại
   (không gọi Viindoo, không ghi dashboard).
2. WO thật trên server (sau khi có target ca đó): quét vài pcs → kiểm `/admin/package` có id log → `check_dashboard.sql` câu 6 có dòng log →
   sau khi `_1s` chạy, card TG3PU tăng đúng khung giờ, đúng số pcs.
3. In thử tem thật, đối chiếu bản vẽ tem (SVN-POUCH-030 / SVN-SLING-018): SKU, model, PO, Lot, QTY, barcode quét được.
4. Thử mất mạng (rút mạng máy trạm): quét tiếp, in qua agent, cắm lại → box đồng bộ, không cộng đôi.
5. Kết thúc phiên ở chế độ đã chốt (KQSX): chỉ thử trên lệnh được phép ghi Viindoo, kiểm backorder và số trên Viindoo.

---

## 11. (J) Việc còn mở / chưa xác nhận

- Sửa SP: `_1s` đổi `TG3PU%` → `TG3PU-FG%`; SP Viindoo thêm `NOT LIKE 'TG3PU-FG%'`; xác nhận lại bằng mã nguồn SP sau khi sửa.
- Job SQL Agent gọi `_1s` (và SP Viindoo có chạy định kỳ không).
- Người nhập Daily / Hourly Target mỗi ngày.
- Cấu hình IIS AlwaysRunning / Preload / Application Initialization trên server.
- Xoá 19 dòng log thử mồ côi + dữ liệu phiên / box thử.
- Tắt `WriteDashboardLog` / `PushProduction` trên máy dev.
- Bảng `SVN_production_summary`, `SVN_Production_result_Viindoo_summary`: chưa rõ ai ghi, có theo số mới không.
- Mẫu tem: mã vạch PO ghi cứng `>:PO>5123456`; `x_custcode` Viindoo ghi HW0151 cho 1309 (Dock) trong khi bản vẽ HW0151 là Pouch.
- Agent in: lệnh kiểm tra `~HS` qua agent chưa thử với ZT610 thật; https + máy in HTTP chưa thử.
- Sản phẩm 1322 có trong ProductMapping ở cả `Toast-WSS03-00451` và `TG3PU-WSS03-00451` (không thuộc Toast quét, chỉ lưu ý).
