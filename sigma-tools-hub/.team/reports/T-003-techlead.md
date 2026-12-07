# T-003 — techlead — DONE

## Đã làm
### 1) D17: `appsettings.json` được publish theo app
- `ADR-001` (lên v1.2): bỏ quyết định `CopyToPublishDirectory=Never`, giờ dùng mặc định của SDK là publish theo app như toast. Ghi lại các hệ quả:
  - Người build chịu trách nhiệm file `appsettings.json` của máy mình. `ConnectionStrings:HubSqlite` phải để trống, nếu không server sẽ chạy SQLite.
  - Mỗi lần deploy đều ghi đè `appsettings.json` trên server. Giá trị muốn giữ cố định thì đặt ở `appsettings.Production.json`.
  - .NET gộp mảng theo chỉ số, nên `Hub:SuperAdmins` chỉ được khai ở một file.
- `ADR-004`, `overview.md` (mục 2), `conventions.md` (mục 9): sửa câu "không publish" cho khớp với D17.
- Bảng task trong `.team/reports/T-002-techlead.md` (file `T-101.md` trỏ tới bảng này):
  - T-101: bỏ AC "appsettings.json không vào thư mục publish", thay bằng "được publish theo mặc định".
  - T-110: thêm checklist `appsettings.json` trước khi publish.
  - Hai đoạn cũ trong report vòng 2 được đánh dấu "đã đảo bởi D17".
- **Ảnh hưởng tới Dev (T-101):** nếu đã thêm `CopyToPublishDirectory=Never` vào csproj thì phải bỏ. Ngoài điểm này không có thay đổi nào khác.

### 2) D19: đọc thử Viindoo (một lần, chỉ đọc)
- Script Python tạm ở scratchpad của phiên, ngoài repo. Script đọc thông tin kết nối lúc chạy từ `~/work/toast-sigma/src/Toast.Web/appsettings.json`, không in ra và không lưu.
  Whitelist chỉ có `search_count`/`search_read` trên 3 model, và assert `limit ≤ 50`. Chạy đúng 1 lần, sau đó đã **xoá** script.
- Gọi `/web/session/authenticate` một lần, 10 lần `search_count` và 1 lần `search_read` (`hr.employee.category`, chỉ field `name`, limit 50). Tên trong mẫu được dùng để đếm khớp regex ngay trong script, không in ra.
  Không gọi method ghi nào.

## Kết quả đọc Viindoo (số tổng hợp, 28/11/2026)
| Chỉ số | Giá trị |
|---|---|
| `hr.employee` active | **162** |
| `hr.employee` đã lưu trữ (inactive) | 92 |
| NV active có `department_id` | **144** (thiếu 18, khoảng 11%) |
| NV active có ít nhất 1 thẻ | 138 |
| NV active có thẻ dạng SVN (`=ilike 'SVN____'` hoặc `'SVN ____'`) | **134** (khoảng 83%; 28 NV active, khoảng 17%, không có thẻ dạng SVN) |
| …trong đó không có phòng ban | **2** |
| `hr.employee.category` tổng | **230** |
| Thẻ dạng SVN (pattern như trên) | **220** |
| Thẻ dạng SVN đang gắn với ít nhất 1 NV active | 129 |
| Mẫu 50 thẻ dạng SVN khớp đúng `^SVN ?\d{4}$` | 50/50 |
| `hr.department` tổng | **36** |
| Mã trùng (ước lượng) | **≤ 5**: 134 NV có thẻ SVN nhưng chỉ có 129 thẻ được dùng, nên có tối đa 5 bản ghi dư |

Giới hạn của phép đo:
- Odoo 16 không có toán tử regex trong domain, mà `search_read` lại bị giới hạn 50 dòng. Vì vậy số "khớp đúng `^SVN ?\d{4}$`" chỉ là ước lượng từ mẫu 50/220 (cả 50 đều khớp).
  Pattern `=ilike 'SVN____'` không kiểm tra 4 ký tự cuối có phải chữ số không.
- Số mã trùng là ước lượng. Phần chênh 5 có thể do mã trùng thật (nhiều NV cùng 1 thẻ) hoặc do 1 NV có 2 thẻ SVN; không phân biệt được trong giới hạn D19.
  Thẻ có khoảng trắng ở giữa dạng khác (ví dụ `SVN 0 886`) và thẻ có khoảng trắng ở đầu hoặc cuối không nằm trong pattern, nên có thể bị đếm thiếu một chút.
  Code thật vẫn chuẩn hoá theo toast (bỏ mọi khoảng trắng).

## Kết luận
1. **Limit 5000 thừa đủ.** Thực tế có khoảng 160 NV active và 230 thẻ, tức gấp hơn 20 lần quy mô hiện tại. Giữ 5000 như toast, không cần phân trang.
   Mỗi giờ đọc 2 lần, dữ liệu vài chục KB, nên cache 1 giờ là ổn.
2. **Rủi ro thiếu phòng ban là thấp.** Chỉ 2 trong khoảng 134 NV đăng nhập được là không có phòng ban. Những NV này chỉ thấy tool công khai và tool gán riêng cho mã của họ, đúng với thiết kế hiện tại.
   36 phòng ban vừa vặn với Select2.
3. **Rủi ro lớn hơn là thiếu thẻ.** Khoảng 28 NV active (17%) không có thẻ dạng SVN nên sẽ bị báo "Nhân viên không tồn tại". Đây là vấn đề dữ liệu (HR gắn thẻ trên Viindoo), không phải vấn đề thiết kế.
   Đề xuất PM báo user và HR trước khi go-live. Có thể nhiều người trong số này không phải công nhân hoặc nhân viên cần dùng hub.
4. **Mã trùng:** có tối đa khoảng 5 trường hợp. Quy tắc của toast (lấy `__last_update` mới nhất, bằng nhau thì id nhỏ nhất, AC-12) xử lý được. Không cần đổi gì.
5. **Không cần đổi thiết kế.** Chỉ cập nhật số liệu thực tế vào `overview.md` mục 8.

## File thay đổi
- `docs/architecture/ADR-001-follow-toast-skeleton.md` (v1.2 theo D17)
- `docs/architecture/ADR-004-admin-auth.md` (1 dòng context)
- `docs/architecture/overview.md` (mục 2: publish; mục 8: số liệu thực tế)
- `docs/architecture/conventions.md` (mục 9: publish và checklist)
- `.team/reports/T-002-techlead.md` (dòng T-101, T-110 và đánh dấu đoạn cũ)
- `.team/reports/T-003-techlead.md` (mới)

## Kết quả kiểm tra
- `python3 -I viindoo_probe.py`: chạy thành công 1 lần, chỉ in JSON số liệu như bảng trên. Output đã được lọc thêm qua `grep -v` các dòng chứa `http` hoặc `password` để tránh lộ thông tin.
- Script đã bị xoá khỏi scratchpad sau khi chạy. Không có giá trị kết nối, tên hay mã cá nhân nào trong repo, report hay output.
- Không có code nên không chạy build hay test.

## Câu hỏi / rủi ro / việc còn lại
- PM nên báo user về khoảng 28 NV active không có thẻ SVN (xem kết luận 3).
- Dev T-101: bỏ `CopyToPublishDirectory=Never` nếu đã thêm (D17).

STATUS: DONE T-003
