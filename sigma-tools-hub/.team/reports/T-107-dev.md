# T-107 — dev — DONE

## Đã làm
- Branch `feat/T-107-tool-crud`, tách từ `feat/T-106-admin-auth`. Có 4 commit, chưa push.
- **Từng commit đều build được độc lập.** Đã kiểm bằng worktree tạm trong scratchpad, sau đó đã xoá worktree.
- Các commit:
  - `e591ba0 fix: use escaped range for combining marks in portal search`
  - `dce0fb5 feat: add curated icon list and tool request validation`
  - `4d3cc88 feat: add admin tool CRUD page and JSON API`
  - `fa5fe71 test: cover tool validation, admin CRUD and XSS encoding`

### `ToolPalette` (D7, AC-21)
- Có thêm `Icons`: **150 icon Tabler chọn sẵn**, gồm nhóm nhà xưởng, kho, báo cáo, nhân sự, thiết bị, tài liệu, thông báo… Có `IsIcon`.
- `SafeIcon` giờ chỉ nhận icon **có trong danh sách** (trước đây chỉ kiểm bằng regex), đúng ghi chú review T-105.
- Có test kiểm mọi icon trong danh sách đều tồn tại trong `iconify-icons.css` của Vuexy, không trùng nhau, và có chứa icon mặc định.
- Seed dev: icon `tabler-ban` không có trong danh sách nên đã đổi thành `tabler-lock`.

### Validate phía server: `ToolRequest.Validate()` (AC-22, AC-23)
- **Tên:** bắt buộc, tối đa 100 ký tự.
- **URL:** bắt buộc, tối đa 500 ký tự. Phải là URL tuyệt đối, scheme `http`/`https`, có host.
  Bị từ chối: `javascript:`, `data:`, `ftp:`, đường dẫn tương đối, `example.test` (không có scheme), `http://` (không có host).
- **Icon và màu:** phải nằm trong `ToolPalette`. Để trống thì lấy mặc định.
- **Nhóm:** tuỳ chọn, tối đa 100 ký tự. Để trống thì nhận `null` và hiển thị là "Khác".
- **Thứ tự:** trong khoảng ±99999.
- **Chuẩn hoá văn bản** (review T-105, finding 4), áp dụng cho cả tên và nhóm:
  - Trim, đổi về **NFC**, gộp khoảng trắng hoặc tab/xuống dòng liên tiếp thành 1 dấu cách, bỏ ký tự điều khiển.
  - Nhờ vậy chuỗi "Sản xuất" dạng NFD dán từ nơi khác sẽ trùng với chuỗi gõ tay.
- `ToolVisibility.IsSafeUrl` giờ gọi lại `ToolRequest.IsHttpUrl`, để lúc lưu và lúc render dùng cùng một quy tắc.

### `ToolsController` (`/admin/tools`, `[Authorize]`)
- Làm theo khuôn màn Printer của toast.
- Các route:
  - `GET ""`: trang quản lý.
  - `GET api`: danh sách.
  - `GET api/{id}`: một tool.
  - `POST api`: tạo mới.
  - `POST api/{id}`: sửa.
  - `POST api/{id}/delete`: xoá.
- Mọi POST có `[ValidateAntiForgeryToken]`, đọc token từ header `RequestVerificationToken`.
- Kết quả trả về dạng `{ success, data | id, message | error }`.
- Mỗi lần lưu ghi `UpdatedAt = HubClock.Now` và `UpdatedBy` = mã admin. Lúc tạo thì `CreatedAt = UpdatedAt`.
- Tắt tool chỉ đổi `IsActive`; quyền của tool vẫn giữ nguyên (AC-24).
- Xoá tool thì quyền bị xoá theo nhờ cascade (AC-25).
- Gọi với id không tồn tại thì trả `success: false` kèm thông báo, không ném lỗi.

### Trang `Features/Tools/Index.cshtml` + `wwwroot/js/tools/tools.js`
- **Danh sách:**
  - Bảng gồm: ô icon màu, tên, nhóm (trống hiện "Khác"), URL (mở tab mới), thứ tự, badge Đang bật/Đang tắt và Công khai, ngày cập nhật kèm người cập nhật.
  - Có ô tìm kiếm bỏ dấu, lọc theo trạng thái, nút Thêm, nút Tải lại.
- **Modal thêm/sửa:**
  - Trường: tên, URL, nhóm (gợi ý các nhóm đang có qua `datalist`), thứ tự, công tắc Bật và Công khai.
  - Bảng 12 màu dạng ô vuông; lưới 150 icon có ô tìm icon.
  - Có ô **xem trước tile** cập nhật trực tiếp khi chọn.
- **Xoá:** hỏi xác nhận bằng SweetAlert2 (theo toast). Câu hỏi ghi rõ "Tool và toàn bộ phân quyền của tool sẽ bị xoá vĩnh viễn".
- Có ghi chú cố định D14: "Phân quyền chỉ quyết định hiển thị link trong hub, không chặn truy cập trực tiếp vào trang của tool". Phần phân quyền cụ thể làm ở T-108.
- Mọi dữ liệu đưa vào HTML đều qua `esc()`; xem trước dùng `textContent`.
- `api.js`: thêm `HubApi.getJson` và `HubApi.postJson`. Gặp 401 thì chuyển sang trang login kèm `returnUrl`.

### Các ghi chú review T-105 đã xử lý
- **Finding 1 (test XSS):** tạo tool qua API với tên `<script>alert(1)</script>` và nhóm `"><b>x</b>`.
  - Trang chính chỉ chứa bản đã encode (`&lt;script&gt;…`, `&quot;&gt;&lt;b&gt;…`).
  - JSON của API admin không chứa `<script>` thô.
  - Test này nằm ở `ToolsAdminTests`, không nằm ở `PortalGridTests` như review đề xuất. Lý do: test cần đi trọn luồng từ admin tới portal, và nếu thêm tool vào `PortalGridTests` thì các test đang đếm đúng số tool ở đó sẽ hỏng.
- **Finding 3:** regex bỏ dấu trong `portal.js` đổi sang dạng escape `̀-ͯ`. `tools.js` cũng dùng dạng này.
  - Phát hiện khi làm: chuỗi escape mà tôi gõ trong heredoc bị chuyển thành ký tự thật khi ghi file. Đã sửa bằng cách thay theo byte.
  - Đã grep xác nhận cả 2 file không còn ký tự tổ hợp literal.

## File thay đổi
- `src/SigmaHub.Web/Features/Tools/`: `ToolsController.cs`, `ToolRequests.cs`, `Index.cshtml` (mới); `ToolPalette.cs` (thêm `Icons`)
- `src/SigmaHub.Web/Features/Portal/ToolVisibility.cs` (dùng lại `IsHttpUrl`), `Data/DevSeed.cs` (icon)
- `src/SigmaHub.Web/wwwroot/js/tools/tools.js` (mới), `js/shared/api.js`, `js/portal/portal.js`, `css/site.css` (swatch, lưới icon, tile nhỏ)
- `tests/SigmaHub.Tests/`: `ToolRequestTests.cs`, `ToolsAdminTests.cs` (mới)

Không thêm dependency. SweetAlert2 đã có sẵn trong Vuexy.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`.
- `dotnet build -warnaserror` cho từng commit trong worktree tạm: cả 4 commit đều `Build succeeded`.
- `dotnet test`, chạy 2 lần: `Passed! - Failed: 0, Passed: 253, Skipped: 0, Total: 253`. T-107 có 50 test mới.
  - Có 1 lần fail giữa chừng: `CreatedAt` và `UpdatedAt` lệch nhau 1 tick vì gọi `HubClock.Now` 2 lần. Đã sửa bằng cách cho `CreatedAt = UpdatedAt`.
- `dotnet format --verify-no-changes`: exit 0, sau khi đã chạy `dotnet format`.
- `node --check` cho `tools.js`, `api.js`, `portal.js`: OK.
- Chạy app thật, super admin truyền qua **biến môi trường tạm**, dùng curl:
  - Đăng nhập trả 302. Trang `/admin/tools` có đủ 150 nút icon.
  - `POST api` tạo "Thử curl" thành công. Danh sách có tool này với `updatedBy = SVN0901`. Trang chính hiện tool.
  - Các file `tools.js`, `sweetalert2.js`, `sweetalert2.css` đều trả 200.
  - Xoá thành công.
  - Log server không chứa mật khẩu (grep ra 0 dòng).
- **Chưa kiểm được giao diện trên trình duyệt.** Extension Claude in Chrome báo "Browser extension is not connected".
  Vì vậy modal, chọn icon và màu, và hộp xác nhận SweetAlert2 mới chỉ được kiểm qua `node --check` và qua HTML/API. QA cần kiểm phần này bằng tay hoặc bằng Playwright.
- Test theo AC:
  - **AC-16 (áp dụng cho trang này):** chưa đăng nhập thì `/admin/tools` chuyển sang trang login; gọi API bằng XHR thì trả 401.
  - **Antiforgery:** POST không có header token thì trả 400.
  - **AC-20:** tạo tool thì lưu đúng các trường, có `UpdatedBy` và thời gian, xuất hiện trong danh sách và trên trang chính.
  - **AC-21, AC-22:**
    - Bị từ chối: tên rỗng, URL `javascript:`, icon có thật trong bộ Tabler nhưng không nằm trong danh sách (`tabler-alien`), màu lạ. Không có gì được lưu.
    - Gửi body `null` cũng bị từ chối.
  - **AC-23:** nhóm được trim, để trống thì là "Khác", chuỗi NFD được đổi thành NFC.
  - **AC-24:** tắt tool thì biến mất khỏi trang chính, quyền vẫn giữ.
  - **AC-25:** xoá tool thì quyền bị xoá theo. Xoá lần nữa thì trả `success: false`.
  - **AC-26:** đổi thứ tự thì trang chính đổi thứ tự theo.
  - Sửa tool và sửa với id không tồn tại.
  - Trang có đủ số icon và màu đúng theo `ToolPalette`, có ghi chú D14, có script SweetAlert2.

## Hướng dẫn QA
```fish
cd ~/work/sigma-tools-hub; git checkout feat/T-107-tool-crud
dotnet test
cd src/SigmaHub.Web
set -x Hub__SuperAdmins__0__EmployeeCode SVN0901; set -x Hub__SuperAdmins__0__Password <mật khẩu tự đặt>
dotnet run --launch-profile http     # http://localhost:5138/admin → /admin/tools
set -e Hub__SuperAdmins__0__EmployeeCode; set -e Hub__SuperAdmins__0__Password
```
- **Thêm tool:**
  - Để trống tên hoặc nhập URL `abc` thì ô bị viền đỏ, không gửi request.
  - Chọn màu và icon thì ô xem trước đổi theo. Tìm icon bằng tiếng Anh, ví dụ `chart` hay `user`.
  - Lưu xong thì có thông báo notyf góc phải và tool xuất hiện ở trang chính (nếu đã bật Công khai).
- **Sửa tool:** đổi nhóm, thứ tự, tắt tool, rồi kiểm lại trang chính.
- **Xoá tool:** phải hiện hộp SweetAlert2. Bấm Huỷ thì không xoá; bấm Xoá thì tool biến mất.
- **Thử XSS:** đặt tên tool là `<b>x</b>`. Ở cả bảng admin lẫn trang chính, tên phải hiện đúng chữ `<b>x</b>`, không bị in đậm.

## Câu hỏi / rủi ro / việc còn lại
- **Số icon:** tôi chọn 150 icon, nhiều hơn mức "khoảng 100" ghi trong overview. Nếu user muốn ít hơn hoặc muốn có icon khác thì chỉ cần sửa danh sách trong `ToolPalette.Icons`; test sẽ báo nếu icon không có trong Vuexy.
- **Phân quyền và cảnh báo:** bảng chưa có cột "Chưa gán cho ai" và "N quyền không còn trên Viindoo". Phần này thuộc T-108.
- **Ô tìm icon chỉ dùng tên tiếng Anh**, vì đó là tên trong bộ Tabler. Nếu cần tìm bằng tiếng Việt thì phải đặt nhãn tiếng Việt cho từng icon.
- **Giao diện chưa kiểm trên trình duyệt thật**, như đã nêu ở phần kết quả kiểm tra.
