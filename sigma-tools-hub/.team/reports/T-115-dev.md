# T-115 — dev — DONE

## Đã làm
Branch `feat/T-115-admin-ui-fix`, tách từ `feat/T-108-tool-access` (`32c0300`). Có 2 commit, chưa push. Chỉ `git add` đúng các file code.
- `c3279a8 fix: style admin confirm dialog and row action buttons like toast`
- `28f3a1c test: guard shared confirm dialog and action button style`

### Lỗi modal xác nhận xoá: chụp và đo trực tiếp trên trình duyệt
- Extension Chrome vẫn chưa kết nối. Tôi dùng **headless Chrome qua DevTools Protocol**: một script nhỏ trong scratchpad, profile Chrome tạm, chỉ cho mở `localhost`.
  Script đăng nhập bằng super admin tạm (truyền qua env), mở `/admin/tools`, bấm Xoá, rồi chụp ảnh và đọc computed style.
- **Đo được trước khi sửa:**
  - Tiêu đề màu xám nhạt `rgb(109,107,119)`, vì Vuexy dùng `--bs-body-color` cho tiêu đề.
  - Tiêu đề cỡ **38px** (`2.375rem`) và chiếm hết chiều ngang popup. Vuexy đặt `max-inline-size: 16em` mà không căn giữa. Toast đã từng gặp đúng lỗi này (commit `558e7a9` của toast).
  - Nút Xoá có `me-2`, trong khi Vuexy đã thêm `margin-inline-start: 1rem` cho nút thứ hai, nên khoảng cách giữa 2 nút bị cộng đôi.
  - **Nền mờ không bị lỗi:** container phủ toàn màn hình, `opacity 1`, nền `rgba(0,0,0,.4)`. Đo pixel trên ảnh: vùng trắng thành `(153,153,153)`, đúng bằng 40% màu đen.
- **Cách sửa:**
  - `wwwroot/js/shared/confirm.js` (mới), hàm `HubConfirm.danger({ title, html, confirmText })` trả về `Promise<bool>`:
    - Cấu hình SweetAlert2 dùng chung cho mọi màn admin, giống toast: `icon: 'warning'`, `focusCancel`, `buttonsStyling: false`.
    - Nút dùng class Bootstrap: `btn btn-danger` và `btn btn-label-secondary`, bỏ `me-2`.
    - Tiêu đề truyền qua `titleText` (chữ thuần, không render HTML).
    - Admins (T-109) sẽ dùng lại helper này.
  - `site.css`:
    - Tiêu đề: `margin-inline: auto` (giống toast), `1.5rem`, đậm 600, màu `--bs-heading-color`.
    - Nội dung: màu body, cỡ `.9375rem`.
    - Icon thu nhỏ 80%, padding dưới hợp lý.
  - `tools.js`: hộp xác nhận xoá chuyển sang `HubConfirm.danger`, tên tool vẫn được `esc()`.
- **Chụp và đo sau khi sửa:**
  - Desktop 1440×900: tiêu đề "Xoá tool?" đậm, căn giữa, cỡ cân với icon. Nội dung rõ. Hai nút cách đều. Nền mờ 40%.
  - Bấm Huỷ thì modal đóng, đủ 12 dòng.
  - Điện thoại 390×844: popup vừa màn hình, không vỡ layout.

### Nút cột chức năng: theo label-template của toast
- Mỗi nút là `btn btn-sm btn-icon btn-label-<tone>` (ô vuông nhỏ có nền nhạt theo màu), đặt trong `<div class="d-flex gap-1">`, có `title` (tooltip) và `aria-label`:
  - Phân quyền: `btn-label-warning`, icon `tabler-lock-access`.
  - Sửa: `btn-label-primary`, icon `tabler-edit`.
  - Xoá: `btn-label-danger`, icon `tabler-trash`.
- Thứ tự màu dựa theo toast: sửa màu primary, xoá màu danger, thao tác liên quan khoá dùng warning.
- Các nút được sinh bằng một hàm `actionButton(...)`, để bảng Admins sau này dùng cùng kiểu.
- Header cột có chữ ẩn "Chức năng" (`visually-hidden`) cho trình đọc màn hình.

## File thay đổi
- `src/SigmaHub.Web/wwwroot/js/shared/confirm.js` (mới)
- `src/SigmaHub.Web/wwwroot/js/tools/tools.js`, `wwwroot/css/site.css`, `Features/Tools/Index.cshtml` (thêm script `confirm.js`, header cột)
- `tests/SigmaHub.Tests/AdminUiConventionTests.cs` (mới), `ToolsAdminTests.cs`

Không thêm dependency.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`: `Passed! - Failed: 0, Passed: 297, Skipped: 0, Total: 297`. Tăng 3 test mới so với 294.
  Lần chạy đầu fail 1 test do tôi viết chuỗi assert sai; đã sửa lại assert.
- `dotnet format --verify-no-changes`: exit 0
- `node --check` cho `confirm.js` và `tools.js`: OK
- Test mới:
  - Không file JS nào ngoài `confirm.js` gọi `Swal.fire`. Helper có `buttonsStyling: false`, `focusCancel: true`, `titleText`.
  - `site.css` có phần sửa tiêu đề.
  - Nút hàng có đủ class kiểu label-template, `title` và `aria-label`.
  - Trang `/admin/tools` có nạp `confirm.js`.
- Chạy app thật và chụp bằng headless Chrome theo kết quả đo ở trên.
  - Ảnh **đã xem nhưng đã xoá** các ảnh desktop, vì cột "Cập nhật" có hiện mã NV của admin trong DB local (D28: không lưu mã NV).
  - Còn giữ 1 ảnh modal trên điện thoại, không có mã NV: `/private/tmp/claude-502/-Users-namdng09-work-sigma-tools-hub/403331d9-8640-4d19-8954-4b8a7888071b/scratchpad/shots/t115-after-modal-mobile.png`
  - Đã tắt app.

### Lưu ý về Viindoo khi chạy app (D28 và việc trước D28)
- **Lần chạy đầu của task này** dùng cách PM yêu cầu lúc đó: đặt `Viindoo__Url`, `Viindoo__Db`, `Viindoo__Login`, `Viindoo__Password` = chuỗi rỗng.
  **Cách này không có tác dụng.** App vẫn đọc Viindoo thật: log có 1 lần authenticate và 3 lần `search_read`, đều chỉ đọc và có limit.
  Có vẻ biến môi trường giá trị rỗng không đè được giá trị trong `appsettings.json`.
  Lần đó diễn ra ngay trước khi tin D28 tới. Từ D28 thì việc đọc này đã được cho phép.
- **Đề xuất:** nếu sau này cần chặn Viindoo khi chạy app, hãy đặt `Viindoo__Url` thành một giá trị **không rỗng** nhưng không trỏ tới đâu, ví dụ `http://127.0.0.1:9`, thay vì để rỗng. Tôi chưa kiểm cách này.
- Các lần chạy sau D28 đọc Viindoo thật, chỉ đọc. Output của tôi không in tên hay mã NV, cũng không in tên phòng ban.

## Hướng dẫn QA
- Vào `/admin/tools` và bấm nút Xoá (đỏ) ở một dòng. Kiểm:
  - Nền mờ.
  - Icon cảnh báo.
  - Tiêu đề "Xoá tool?" đậm, căn giữa.
  - Nội dung có tên tool in đậm.
  - Nút Xoá đỏ và Huỷ xám, cách đều; mặc định focus vào Huỷ.
  - Nhấn Esc hoặc Huỷ thì không xoá.
- Rê chuột lên từng nút trong cột chức năng thì có tooltip. Màu nút: Phân quyền cam, Sửa tím, Xoá đỏ.
- Thử ở độ rộng điện thoại.

## Câu hỏi / rủi ro / việc còn lại
- Cỡ tiêu đề tôi chọn `1.5rem`, nhỏ hơn mức `1.875rem` của toast, vì nội dung hộp xác nhận của hub ngắn. Muốn giống hệt toast thì chỉ cần sửa 1 dòng CSS.
- Tooltip đang dùng `title` gốc của trình duyệt, giống toast. Nếu muốn tooltip kiểu Bootstrap thì phải khởi tạo thêm bằng JS.
