# T-107 — techlead — DONE (approve)

## Đã làm
- Review 3 commit `dce0fb5`, `4d3cc88`, `fa5fe71` (cùng nit regex `e591ba0`) trên worktree `../sigma-tools-hub-techlead`, checkout ở chế độ detached tại `fa5fe71`. Không đụng repo chính.
  Review theo nội dung, nên vẫn áp dụng được nếu Dev rebase và hash đổi.
- Đọc `ToolRequests.cs`, `ToolsController.cs`, `ToolPalette.cs` (danh sách icon), `Index.cshtml`, `tools.js`, `api.js`, phần sửa trong `ToolVisibility`/`DevSeed`, `ToolRequestTests`, `ToolsAdminTests`.
- Không sửa code, không sửa docs.

## File thay đổi
- `.team/reports/T-107-techlead.md` (file này)

## Kết quả kiểm tra (tự chạy trong worktree, tại `fa5fe71`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test`, lần 1 | `Passed! - Failed: 0, Passed: 253, Skipped: 0, Total: 253` (11 s) |
| `dotnet test`, lần 2 | `Passed! - Failed: 0, Passed: 253, Skipped: 0, Total: 253` (11 s) |
| `dotnet format --verify-no-changes` | exit 0 |
| Quét byte ký tự tổ hợp U+0300–U+036F literal trong `portal.js`, `tools.js` | Không còn (T-105 nit 3 đã sửa) |
| `git log -p e966e2e..fa5fe71` tìm mật khẩu, chuỗi kết nối, lời gọi log mới | Không có |

Dòng `POST /error - 500` trong output test là log của test `/error` có sẵn từ T-104, không phải lỗi.

## Các điểm PM yêu cầu kiểm
- **Validate phía server: đạt** (`ToolRequests.cs:31-62`).
  - **URL:** bắt buộc, tối đa 500 ký tự (khớp cột DB). Phải là URL tuyệt đối, scheme http/https, có host.
    - Test từ chối: `javascript:` (cả chữ hoa), `data:`, `ftp:`, đường dẫn tương đối, thiếu scheme, `http://`.
    - Portal dùng lại cùng hàm `IsHttpUrl` khi render, nên quy tắc lúc lưu và lúc hiện là một.
  - **Icon:** phải thuộc danh sách 150 icon, không chỉ khớp regex. Đúng ghi chú review T-105.
    - Test: `tabler-alien` (có trong Tabler nhưng ngoài danh sách) và chuỗi chứa `"` đều bị từ chối.
    - Có test kiểm mọi icon trong danh sách đều tồn tại trong CSS của Vuexy.
  - **Màu:** phải thuộc 12 màu của `ToolPalette`.
  - **NFC:** tên và nhóm được trim, đổi về NFC, gộp khoảng trắng, bỏ ký tự điều khiển. Có test chuỗi NFD. T-105 finding 4 đã xử lý.
  - **Độ dài:** tên và nhóm 100, URL 500, khớp `HubDbContext`. Thứ tự trong ±99999.
  - **Mass assignment:** không có. Body chỉ có 8 trường cho phép; `Id`, `CreatedAt`, `UpdatedBy` do server gán.
- **Test XSS: đạt** (`ToolsAdminTests.cs:240-259`).
  - Tạo tool qua API với tên `<script>alert(1)</script>` và nhóm `"><b>x</b>`.
  - Trang chính chỉ chứa bản đã encode. JSON của API admin không chứa `<script>` thô.
  - Đặt test ở `ToolsAdminTests` thay vì `PortalGridTests`: **chấp nhận**, lý do của Dev hợp lý.
  - Phía JS admin: mọi chuỗi đưa vào `innerHTML` (bảng, hộp xác nhận SweetAlert2 `html:`) đều qua `esc()`, có encode cả `"` và `'`. Ô xem trước dùng `textContent`. `id` và `sortOrder` là số.
- **Antiforgery cho API JSON: đạt.**
  - Mọi POST (`api`, `api/{id}`, `api/{id}/delete`) có `[ValidateAntiForgeryToken]`.
  - Token gửi qua header `RequestVerificationToken`, đúng tên header mặc định của ASP.NET Core.
  - Có test: POST không có header thì trả 400.
  - Xoá dùng POST, không dùng GET hay DELETE, nên không bị gọi qua link.
- **Phân quyền truy cập: đạt.**
  - `[Authorize]` trên cả controller, scheme mặc định là `HubAdmin`. Cookie NV (`HubEmployee`) không vào được.
  - Gọi bằng XHR khi chưa đăng nhập thì trả 401, không trả 302 (có test).
- **Cascade khi xoá: đạt.**
  - FK `Hub_ToolAccess → Hub_Tool` có `ON DELETE CASCADE` (đã có từ T-102, cả trong `001_Init.sql`).
  - Test thêm quyền cho tool rồi xoá: cả tool lẫn quyền đều mất. Xoá lần 2 thì trả `success: false`.
  - Tắt tool chỉ đổi `IsActive`, quyền vẫn giữ (AC-24, có test).
  - Hộp xác nhận ghi rõ "toàn bộ phân quyền của tool sẽ bị xoá vĩnh viễn".
- **UpdatedBy: đạt.**
  - `Apply` gán `UpdatedAt = HubClock.Now` và `UpdatedBy` = claim mã admin ở cả tạo lẫn sửa (`ToolsController.cs:95-96`). Lúc tạo thì `CreatedAt = UpdatedAt`.
  - Có test kiểm `updatedBy` = mã super admin và thời gian. Bảng admin hiện ngày giờ kèm người cập nhật.
- **Ghi chú D14 trên màn hình: đạt.**
  - `Index.cshtml:15-18` có khối cố định "Phân quyền chỉ quyết định hiển thị link trong hub, không chặn truy cập trực tiếp vào trang của tool." Có test kiểm.

## Findings
| # | File:line | Mức | Vấn đề | Đề xuất |
|---|---|---|---|---|
| 1 | `src/SigmaHub.Web/Features/Tools/ToolsController.cs:43-47, 58-65` | nit | Body JSON sai kiểu (ví dụ `sortOrder: "abc"` hoặc `1e10`) làm model binding trả `req = null`, nên API báo "Vui lòng nhập tên tool." Thông báo này gây hiểu nhầm. Giao diện luôn gửi số nên người dùng thường không gặp. | Nếu `!ModelState.IsValid` thì trả `error = "Dữ liệu gửi lên không hợp lệ."` |
| 2 | `src/SigmaHub.Web/Features/Tools/ToolRequests.cs:79` | nit | `Clean` chỉ bỏ ký tự điều khiển (Cc) và khoảng trắng. Ký tự định dạng (Cf) như zero-width space U+200B hay RTL override U+202E vẫn được giữ, nên "Kho" và "Kho" kèm một ký tự vô hình sẽ thành 2 nhóm khác nhau. Không gây XSS. | Bỏ thêm ký tự có `char.GetUnicodeCategory(c) == UnicodeCategory.Format` |
| 3 | `src/SigmaHub.Web/wwwroot/js/tools/tools.js:63` | nit | Bảng admin đưa `r.url` vào `href` mà không kiểm scheme như portal (`IsSafeUrl`). Chỉ khai thác được nếu có dữ liệu xấu ghi thẳng vào DB, vì API đã chặn. | Không bắt buộc. Nếu muốn: chỉ render `<a>` khi URL bắt đầu bằng `http://` hoặc `https://`, nếu không thì hiện chữ thường |
| 4 | `src/SigmaHub.Web/Features/Portal/ToolVisibility.cs:82` | nit | Portal giờ phụ thuộc `Features/Tools/ToolRequest`, nên 2 feature dính vào nhau. Đã có tiền lệ là `ToolPalette` cũng nằm ở `Tools`. | Chấp nhận. Nếu sau này có thêm hàm dùng chung thì chuyển `IsHttpUrl` và `ToolPalette` sang `Shared/` |

Không có finding mức blocker, major hay minor.

## Câu hỏi / rủi ro / việc còn lại
- **150 icon thay vì khoảng 100:** chấp nhận. Overview chỉ ghi số gần đúng, và có test chặn icon không tồn tại.
- **Giao diện chưa được kiểm trên trình duyệt thật** (Dev không kết nối được extension): modal, chọn icon và màu, SweetAlert2, notyf. Đề nghị QA kiểm bằng tay theo hướng dẫn trong report của Dev, gồm cả bước thử XSS `<b>x</b>` trên bảng admin, vì phần `esc()` trong JS không có unit test.
- **T-107 tách từ T-106,** và T-106 đang ở trạng thái CHANGES_REQUESTED. Sau khi Dev rebase lên bản T-106 đã sửa, PM nên chạy lại test trên T-107. Tôi không cần review lại T-107 nếu phần rebase không đụng tới các file liệt kê ở trên.
- T-108 sẽ thêm cột "chưa gán cho ai" và "N quyền không còn trên Viindoo" (D11) vào bảng này.

STATUS: DONE T-107
