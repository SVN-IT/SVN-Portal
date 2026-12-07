# So sánh hệ thống cũ (Twist) và hệ thống mới (Toast): tài liệu nguồn cho slide

> Tài liệu dùng để **thiết kế 2–3 slide**. Dữ kiện đã kiểm chứng từ code (SVN-Portal: `TwistController.cs`, `Views/Twist/Index.cshtml`,
> `Areas/TwistAdmin`; repo Toast) hoặc dữ liệu Viindoo đã đọc. Số **ước tính** ghi rõ "ước tính", số **chưa đo** ghi "cần đo khi chạy thử".
> Không tự thêm số liệu ngoài tài liệu này.

## 0. Thông điệp và bố cục (cho người làm slide)

**Thông điệp chính:** *Công nhân vẫn quét → in tem như cũ. Khác biệt nằm ở phía sau: Toast an toàn hơn, tem chuẩn và làm nhanh hơn,
quản lý mọi thứ trên màn hình, không dừng line khi mất mạng / sập server / cập nhật phần mềm, số lượng luôn sát thực tế.*

Nói rõ trên slide: **phần thao tác quét – in của công nhân không khác** (không nhận là cải tiến). Điểm nhấn là **Twist có rất ít chức năng**,
Toast có cả hệ thống quản lý phía sau.

**Bố cục 3 slide:**
1. **"Cùng quét – in tem, khác ở phía sau"**: trái = Twist (4 màn, danh sách ngắn, màu xám / đỏ), phải = Toast (14 màn quản trị + trạm,
   màu xanh), giữa 1 mũi tên. Dưới cùng 3 con số lớn: **4 → 14 màn**, **1 → 4 cách in**, **mất mạng: dừng line → vẫn chạy**.
2. **7 cải tiến chính** (lưới 7 thẻ hoặc 2 cột): mỗi thẻ = icon · tên · Twist (1 dòng) → Toast (1 dòng) · lợi ích (in đậm).
3. **Giảm 8 lãng phí (DOWNTIME)**: lưới 2×4, mỗi ô: chữ cái · tên lãng phí · 1 dòng Toast giảm gì. Góc dưới: các chỉ số sẽ đo khi chạy thử.

Giọng văn ngắn, mỗi ô ≤ 2 dòng; tiếng Việt, thuật ngữ giữ nguyên: WO, box, pcs, PO, Lot ID, KQSX, Viindoo, dashboard, ZPL.

## 1. Twist có gì / Toast có gì (slide 1)

| | Twist (SVN-Portal) | Toast |
|---|---|---|
| Màn hình | 4: trạm quét `/Twist`, dashboard Twist, Mẫu tem, In tem (`Areas/TwistAdmin`) | 14 + trạm: Trạm quét · In tem · Đóng gói · Phiên làm việc · Log trạm · Cài đặt · Sản phẩm · Mẫu tem · Biến tem · Máy in · Tra cứu Lệnh SX · Sản phẩm Viindoo · Đơn bán (+ màn thử /toastv2) |
| Dữ liệu sản phẩm | File JSON sửa tay (60 SKU `twist_sku_alias.json`), PO hàng EU lưu file JSON | Màn Sản phẩm, đọc Viindoo |
| Biến trên tem | Chỉ `{PO}` | Bảng biến: tự điền từ WO / đơn bán / box / hệ thống, giá trị riêng trong mẫu, nhập tay |
| Cách in | 1 (TCP qua server) | 4 (Server TCP, HTTP trực tiếp, TCP / USB qua agent trên máy trạm), tự đổi 300 ↔ 600 dpi |
| Quyền | Mật khẩu chung `123` ghi trong JavaScript (ai mở trình duyệt cũng xem được) | Tài khoản admin + PIN leader kiểm ở server |
| Log | Chỉ log in tem (lỗi log thì bỏ qua) | Log lỗi trạm + lỗi server có mã `E-xxxx`, phiên làm việc, lần xác nhận, box, KQSX |

## 2. Bảy cải tiến chính (slide 2)

### 1. An toàn khi vào làm: màn xác nhận
- **Twist:** nhập WO là quét, không kiểm gì; không biết ai làm.
- **Toast:** modal xác nhận trước khi quét: Lệnh SX · Ca · BoM · Sản phẩm · Pcs/box · Mã quét pcs · PO · Lot ID · Mẫu tem · Máy in, dòng sai tô đỏ
  và **không cho vào làm**. Công nhân nhập mã NV (kiểm với Viindoo). Pcs/box Toast lệch Viindoo → chặn.
- **Lợi ích:** chặn sai sót **trước khi** in tem sai, truy được ai làm, ca nào, giá trị tem nào.

### 2. Tạo / sửa tem nhanh và chuẩn
- **Twist:** mỗi mẫu là ZPL cứng, chỉ thay `{PO}`; giá trị dài / ngắn làm lệch vị trí → phải sửa tay ZPL từng mẫu.
- **Toast:**
  - **Nhân bản** mẫu thành mẫu mới (giữ ZPL + biến) → làm mẫu cho sản phẩm / khách khác trong vài phút.
  - **Biến tem**: 1 thiết kế dùng cho nhiều bên, chỉ đổi giá trị (part number khách, PO, Lot, model, số lượng…).
  - **Chuẩn hoá**: dán ZPL xuất từ ZebraDesigner → chọn biến, tick căn giữa → chữ và barcode **luôn đúng vị trí dù giá trị dài ngắn**
    (barcode tự thu nhỏ cho vừa khung).
  - **Xem trước = bản in**, tự đổi DPI 300 ↔ 600 (không phải làm 2 mẫu).
- **Lợi ích:** thời gian tạo / sửa tem giảm đáng kể (**cần đo**: phút làm 1 mẫu mới, số lần in thử – sửa).

### 3. Quản lý trên màn hình, không đụng DB bằng tay
- **Twist:** sửa pcs/box, barcode, PO EU = sửa file JSON trên server; sửa sản lượng = sửa dòng log; không có màn box, phiên.
- **Toast:** mọi thứ có màn: sản phẩm, mẫu tem, máy in, box, phiên, cài đặt (ca, PIN, chế độ KQSX, tài khoản), tra cứu Viindoo chỉ đọc.
- **Lợi ích:** không ai phải chạy SQL / sửa file trên server → **an toàn**, có kiểm tra dữ liệu, ai cũng thao tác được.

### 4. Báo lỗi đầy đủ, có log
- **Twist:** hàm in **bỏ qua kết quả**, luôn báo "Print successfully" kể cả khi máy in không kết nối (`ToolsHelper.PrintTwistLabelByTCP`);
  lỗi hiện bằng `alert`; không lưu log lỗi.
- **Toast:** thông báo rõ **việc gì · Lý do · Xử lý**; lỗi in giữ box ở trạng thái chưa in để In lại; log lỗi mọi máy trạm + lỗi server có
  mã `E-xxxx` → IT tra ở màn Log trạm.
- **Lợi ích:** không mất tem âm thầm, xử lý sự cố nhanh, có bằng chứng.

### 5. Chạy liên tục: mất mạng, sập server, cập nhật phần mềm
- **Twist:** mỗi pcs gọi server để kiểm tra (`ValidatePcs`) → mất mạng là dừng line; box đang quét chỉ nằm trong RAM trình duyệt → tải lại
  trang là **mất**, phải quét lại.
- **Toast:**
  - Đếm pcs ngay trên máy, gửi server theo lô; **mất mạng / sập server vẫn quét và in tem** (qua agent máy trạm), có lại tự đồng bộ, **không
    cộng đôi**.
  - **Cập nhật phiên bản khi line đang chạy**: trạm giữ hàng chờ, server lên lại thì gửi tiếp, không phải đăng nhập / tải lại; cuối màn có
    dòng phiên bản để biết máy đang chạy bản nào.
- **Lợi ích:** không dừng line vì sự cố hạ tầng hay vì triển khai bản mới (**cần đo**: phút dừng line / tháng).
- Ước tính số lượt gọi server cho 1 box 30 pcs: Twist **32** (30 kiểm tra + in + log), Toast **~6** (gửi mỗi 5 pcs) hoặc **1** (gửi khi đủ box).

### 6. Quản lý box (package) an toàn, số luôn sát thực tế
- **Twist:** chỉ biết "đã in bao nhiêu box"; tiến độ WO đếm trong trình duyệt, **tự về 0 mỗi ngày**, mỗi máy một số.
- **Toast:**
  - Mỗi box có trạng thái (đang quét / đã đóng), số box liên tục theo lệnh, ca sau / máy khác làm tiếp đúng box dở.
  - Đóng box thiếu, sửa số, xoá, in lại: qua Menu có PIN leader; **chặn sửa làm tổng thấp hơn số đã nhập Viindoo**.
  - Dashboard = **đúng số pcs đã quét** (cả box dở), sửa / xoá box thì số dashboard tự khớp.
  - Mất mạng: box vẫn ghi nhận trên máy, có mạng lại đồng bộ đúng số.
- **Lợi ích:** số lượng trên hệ thống luôn khớp thực tế, không phải đối soát tay.

### 7. Dữ liệu đúng nguồn, KQSX tự động
- **Twist:** dữ liệu JSON tay (đã lệch Viindoo); từng đẩy KQSX **mỗi box 1 lần** → NM/MO/04963 bị tách **280 lệnh** (279 lệnh × 2 pcs trong 68 phút,
  27/08/2026), sau đó tắt hẳn → Staff PD nhập tay (lệnh 06228: 6912 pcs, 05235: 3456 pcs).
- **Toast:** PO / Lot lấy từ đơn bán đúng dòng; KQSX nhập **1 lần khi chốt ca**, tiêu hao NVL đúng BoM, Viindoo lệch thì cảnh báo để kiểm tra.
- **Lợi ích:** bỏ nhập tay, không đẻ lệnh rác trên Viindoo.

## 3. Giảm 8 lãng phí Lean – DOWNTIME (slide 3)

| | Lãng phí | Toast giảm thế nào (1 dòng cho slide) |
|---|---|---|
| D | Defects – lỗi | Màn xác nhận chặn dữ liệu sai; tem chuẩn vị trí; báo lỗi in thật, không mất tem âm thầm |
| O | Overproduction – làm thừa | Tiến độ theo lệnh trên server; KQSX không nhập vượt SL lệnh |
| W | Waiting – chờ | Không dừng line khi mất mạng / sập server / cập nhật bản mới |
| N | Non-utilized talent – lãng phí người | Bỏ nhập tay KQSX, bỏ sửa file / DB; người tập trung xử lý ngoại lệ |
| T | Transportation – chuyển dữ liệu thừa | 1 luồng quét → dashboard + Viindoo, không qua người trung gian |
| I | Inventory – dở dang không kiểm soát | Box dở lưu và theo dõi trên hệ thống; không đẻ backorder rác |
| M | Motion – thao tác thừa | Không quét lại khi tải trang; nhân bản mẫu tem; Menu F2 gom thao tác |
| E | Extra-processing – xử lý thừa | Không sửa ZPL từng mẫu; không đối soát tay; tra lỗi bằng mã |

**Chỉ số sẽ đo khi chạy thử** (để "đang đo", không bịa số):
- Phút tạo 1 mẫu tem mới / sửa 1 mẫu (Twist vs Toast).
- Số lần in lại / tem lỗi mỗi ca.
- Phút Staff PD nhập KQSX mỗi ngày (Toast mục tiêu 0).
- Phút dừng line do mất mạng / server / cập nhật phần mềm.
- Độ lệch sản lượng dashboard vs thực tế cuối ca.

## 4. Lưu ý khi trình bày

- Toast **chưa chạy sản xuất thật**: cải tiến nêu theo thiết kế + lỗi đã thấy trong code / dữ liệu Twist; hiệu quả thời gian cần đo khi chạy thử.
- Barcode pcs là mã chung theo SKU: cả 2 hệ thống chống **quét sai mã**, không chống **quét trùng**.
- 280 lệnh tách là đợt Twist chạy thử 27/08/2026 rồi tắt: nêu như bài học, không phải lỗi hằng ngày.
