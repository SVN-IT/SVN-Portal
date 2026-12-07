# T-108 — dev — DONE (có sự cố cần PM xử lý, xem mục đầu)

## ⚠ Sự cố: lần chạy thử app đã đọc Viindoo THẬT
- **Đã xảy ra gì:**
  - Để kiểm API phân quyền, tôi chạy app dev (`dotnet run`). Super admin được truyền qua biến môi trường tạm như quy ước.
  - Tôi tưởng `src/SigmaHub.Web/appsettings.json` vẫn để trống mục Viindoo như lúc tôi tạo ở T-101.
  - Thực tế file này **đã được ai đó điền đủ `Viindoo:Url/Db/Login/Password` lúc 10:20 ngày 28/11**. Không phải tôi điền. File gitignore, không commit.
- **Hệ quả:** app đã gọi Viindoo thật đúng 4 request (đếm trong log, host đã được che):
  - 1 lần `/web/session/authenticate`.
  - 3 lần `/web/dataset/call_kw` `search_read`: `hr.employee.category` (limit 5000), `hr.employee` (limit 5000), `hr.department` (limit 1000).
  - **Chỉ đọc.** Whitelist của `ViindooRpc` không cho gọi hàm ghi nào.
  - Tuy vậy, việc đọc này **không được user cho phép** (CLAUDE.md và conventions §8 yêu cầu phải có user cho phép qua PM). Limit cũng lớn hơn mức ≤ 50 của D19.
- **Dữ liệu lộ ra:**
  - Output curl trong phiên của tôi có in **danh sách tên phòng ban thật** (36 phòng ban, dữ liệu tổ chức). Không in tên hay mã nhân viên nào.
  - Dữ liệu NV chỉ nằm trong cache RAM của process; đã tắt app nên đã mất.
  - **Không có gì từ Viindoo được ghi vào repo hay vào report này.**
  - Trong `hub-dev.db` (local, gitignore), tool seed "Bảng lương" được lưu lại phân quyền với đúng các giá trị seed (phòng ban `1`, mã `SVN0001`). Một lần lưu thử với `SVN0002` bị từ chối đúng như AC-32.
- **Đã làm sau khi phát hiện:**
  - Dừng app.
  - **Không chạy app thêm lần nào nữa.**
  - Không sửa `appsettings.json`. File này có thể do người khác cố ý điền (ví dụ QA), nên để PM quyết.
- **Đề xuất PM:**
  1. Xác nhận ai đã điền Viindoo vào file này và vì sao.
  2. Nếu không có user cho phép thì xoá giá trị Viindoo trong file đó. Từ nay agent nào chạy app cũng phải kiểm mục Viindoo trước.
  3. Báo user về 4 request chỉ đọc nêu trên.
- Từ phía tôi, đề xuất thêm vào quy trình: trước khi chạy app, kiểm mục `Viindoo` trong `appsettings.json` (chỉ kiểm có giá trị hay không, không in giá trị). Tôi đã làm vậy khi điều tra, nhưng lẽ ra phải làm **trước** khi chạy.

## Đã làm
Branch `feat/T-108-tool-access`, tách từ `feat/T-107-tool-crud` (`7c1ad5c`). Có 4 commit, chưa push. Đã kiểm trong worktree tạm: từng commit đều build `-warnaserror` được.
- `693582a fix: address T-107 review nits on tool input and admin links`
- `de1df59 feat: add access marks, permission plan and admin Viindoo lookups`
- `d4c7cae feat: add tool permission editor with D11 marks and unassigned warning`
- `323c2d0 test: cover access marks, permission saving and portal effect`

Commit chỉ `git add` đúng các file code, không đụng `.team/`, `docs/`, `CLAUDE.md`. `.gitignore` đang có thay đổi chưa commit, không phải của tôi, tôi để nguyên.

### Các nit của review T-107 (`693582a`)
- **#1:** body JSON sai kiểu (`sortOrder: "abc"`, `1e10`, JSON hỏng) → `!ModelState.IsValid` → trả "Dữ liệu gửi lên không hợp lệ.". Áp dụng cho cả tạo, sửa và lưu phân quyền.
- **#2:** `Clean` bỏ thêm ký tự `UnicodeCategory.Format`, ví dụ U+200B, U+202E, U+200D, U+FEFF.
- **#3:** bảng admin chỉ tạo link `<a>` khi URL bắt đầu bằng `http(s)://`. URL khác hiện dạng chữ đỏ.
- **Phát hiện thêm:** khi gõ chuỗi escape như `​` hay `﻿` vào lệnh, chúng bị chuyển thành ký tự thật trong file (giống lỗi regex ở T-107).
  - Một comment trong `ToolRequests.cs` và test BOM trong `SqlScriptTests.cs` đã bị dính. Đã sửa: comment ghi bằng chữ "U+200B", test dùng escape `'﻿'`.
  - Đã quét toàn bộ `src/` và `tests/` (bỏ qua `themes`, `bin`, `obj`, `Migrations`): **không còn ký tự loại Cf hay Mn literal nào.** Riêng BOM ở đầu các file migration do EF sinh thì giữ nguyên.

### `AccessCheck` (D11, ADR-003)
- Hàm thuần `IsOrphan(kind, value, employees, departments)`:
  - Trả `true` khi không còn trên Viindoo, `false` khi còn, `null` khi directory tương ứng không đọc được.
  - Mỗi loại quyền xét theo directory của chính nó.
  - Giá trị phòng ban không phải số, hoặc `kind` lạ, thì trả `true`.
- `Mark(...)` trả về `AccessView` đã sắp xếp. `CountOrphans` trả `null` nếu có bất kỳ mục nào là `null`.
- **Không bao giờ xoá quyền tự động.**

### `ToolAccessRequest.Plan` (AC-32, AC-42, REQ Q9)
- Request mang **toàn bộ** trạng thái mong muốn: `isPublic`, `departments[]`, `employees[]`. Giá trị trùng được gộp lại; tối đa 500 quyền.
- Chỉ **mục mới** mới bị kiểm với Viindoo:
  - Mã NV mới phải đúng dạng và đang active (AC-32). Phòng ban mới phải có trên Viindoo.
  - Nhãn của mục mới lấy theo tên trên Viindoo.
- Mục đã có thì giữ nguyên, kể cả khi đã không còn trên Viindoo (Q9), và giữ nhãn cũ.
- Viindoo lỗi: vẫn lưu hoặc gỡ được mục đã có; thêm mục mới thì bị từ chối với "Không kiểm tra được Viindoo…".

### API
- `GET /admin/tools/api` thêm các trường:
  - `departmentCount`, `employeeCount`.
  - `unassigned`: không công khai và không có quyền nào, bất kể tool đang bật hay tắt (AC-31, Q8).
  - `orphanCount`: số quyền không còn trên Viindoo (D11). Là `null` khi Viindoo không đọc được.
  - `viindooAvailable` (AC-43).
- `GET /admin/tools/api/{id}/access`: `{ id, name, isPublic, items[{kind, value, label, orphan}] }` kèm `viindooAvailable`.
- `POST /admin/tools/api/{id}/access`: có antiforgery.
  - Xoá các quyền bị bỏ, thêm quyền mới với `CreatedBy` là mã admin, cập nhật `IsPublic`, `UpdatedAt`, `UpdatedBy`.
  - Tất cả nằm trong **1 lần `SaveChanges`**, tức 1 transaction.
  - Có lỗi thì không đổi gì.
- `Features/Viindoo/ViindooController.cs` (`[Authorize]`, đọc từ cache):
  - `GET /admin/viindoo/departments`: danh sách phòng ban, sắp theo tên (vi-VN), kèm `available`.
  - `GET /admin/viindoo/employees/{code}`: tên và phòng ban của mã; không có hoặc không đọc được thì trả lỗi kèm `available`.

### Giao diện (`Index.cshtml`, `tools.js`)
- **Cột "Phân quyền"** có các badge:
  - Công khai / N phòng ban / M mã NV.
  - **Chưa gán cho ai** (AC-31).
  - **N quyền không còn trên Viindoo** (D11).
- **Cảnh báo** "Không kiểm tra được trạng thái nhân viên trên Viindoo…" khi `viindooAvailable = false` (AC-43).
- **Nút Phân quyền** (`tabler-lock-access`) mở modal:
  - Ghi chú D14 (AC-44, có ở cả danh sách lẫn trong modal), kèm câu "phòng ban cha không tự bao phòng ban con" (D10).
  - Công tắc Công khai (AC-27).
  - **Select2 chọn nhiều phòng ban** (thư viện có sẵn trong Vuexy). Phòng ban đã lưu nhưng Viindoo không còn vẫn hiện với nhãn "(không còn trên Viindoo)" và gỡ được.
  - **Ô thêm mã NV:** nhập `SVN` + 4 số, tra `employees/{code}` trước khi thêm (AC-32).
  - Danh sách mã có nhãn đỏ "Không còn trên Viindoo" cho mã đã nghỉ (AC-40) và nút gỡ (AC-42).
  - Danh sách mã được dựng bằng `textContent`, không dùng `innerHTML` cho dữ liệu.

## File thay đổi
- `src/SigmaHub.Web/Features/Tools/`: `AccessCheck.cs`, `ToolAccessRequest.cs` (mới); `ToolsController.cs`, `ToolRequests.cs`, `Index.cshtml`
- `src/SigmaHub.Web/Features/Viindoo/ViindooController.cs` (mới)
- `src/SigmaHub.Web/wwwroot/js/tools/tools.js`
- `tests/SigmaHub.Tests/`: `AccessCheckTests.cs`, `ToolAccessAdminTests.cs` (mới); `ToolRequestTests.cs`, `ToolsAdminTests.cs`, `SqlScriptTests.cs`

Không thêm dependency. Select2 có sẵn trong Vuexy.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`: `Passed! - Failed: 0, Passed: 294, Skipped: 0, Total: 294`. T-108 có 35 test mới, gồm cả test cho các nit.
- `dotnet format --verify-no-changes`: exit 0
- `node --check wwwroot/js/tools/tools.js`: OK
- Build từng commit trong worktree tạm: 4/4 `Build succeeded`.
- Chạy app thật: xem mục **Sự cố** ở trên.
  - Các API trả đúng: danh sách có đủ các trường mới; lưu quyền giữ nguyên mục cũ; thêm mã không tồn tại thì bị từ chối; `select2.js` và `select2.css` trả 200. Log không chứa mật khẩu super admin.
  - Kết quả này có được trên dữ liệu Viindoo thật mà không được phép, nên **không dùng làm bằng chứng kiểm thử chính**. Bằng chứng chính là các test tự động với stub.
- **Giao diện trình duyệt: chưa kiểm** (extension Chrome chưa kết nối, như ở T-107).
- Test theo AC (stub, không gọi mạng):
  - **AC-27:** bật công khai thì ai cũng thấy, kể cả chưa nhập mã. Tool vẫn chỉ hiện 1 lần.
  - **AC-28, D10:** gán phòng ban 5 thì NV phòng 5 thấy. NV phòng con 6 không thấy (trừ khi được gán riêng). NV không có phòng ban không thấy.
  - **AC-29:** gán `SVN0903` thì người đó thấy.
  - **AC-30:** được gán qua cả phòng ban lẫn mã riêng, cộng công khai, thì tool vẫn chỉ hiện 1 lần.
  - **AC-31:** tool không công khai và chưa gán ai thì có cờ `unassigned`, kể cả khi tool đang tắt.
  - **AC-32:** mã `0100` (không có trên Viindoo) và `abc` bị từ chối, DB và cờ công khai giữ nguyên.
  - **AC-40, D11:** `orphanCount = 2`; chi tiết đánh dấu đúng `true`/`false` từng mục.
  - **AC-41:** mã đã nghỉ không nhận diện được nên không thấy tool; quyền vẫn còn trong DB.
  - **AC-42, Q9:** lưu lại vẫn giữ mục đã nghỉ; admin gỡ thì mục bị xoá.
  - **AC-43:** Viindoo lỗi:
    - `viindooAvailable = false`, `orphanCount = null`, mọi `orphan = null`.
    - Vẫn gỡ được quyền; thêm phòng ban mới thì bị từ chối.
    - Các API tra cứu trả `available = false`.
  - **AC-44:** ghi chú D14 xuất hiện 2 lần trên trang (danh sách và modal).
  - Bảo mật:
    - Các API tra cứu và API phân quyền trả 401 khi chưa đăng nhập.
    - Lưu thiếu antiforgery thì trả 400; body sai kiểu thì trả "Dữ liệu gửi lên không hợp lệ."; id không tồn tại thì trả lỗi.
    - `stub.AssertReadOnly()` pass.
  - Unit test `AccessCheck` và `Plan`: 15 trường hợp.

## Hướng dẫn QA
- **Trước khi chạy app:** kiểm mục `Viindoo` trong `src/SigmaHub.Web/appsettings.json`. Hiện đang có giá trị thật, xem mục Sự cố. Chưa có user cho phép qua PM thì **không chạy** khi còn giá trị đó.
- `dotnet test --filter "FullyQualifiedName~Access"`.
- Kiểm tay bằng Playwright với stub, hoặc sau khi PM xử lý cấu hình Viindoo:
  - Bảng có cột Phân quyền với các badge.
  - Modal: Select2 chọn và bỏ phòng ban; thêm mã sai thì báo lỗi ngay dưới ô; gỡ mã; Lưu.
  - Trang chính thay đổi đúng theo quyền vừa lưu.

## Câu hỏi / rủi ro / việc còn lại
- **Sự cố Viindoo ở trên cần PM xử lý trước khi ai chạy app tiếp.**
- **Công tắc "Công khai" có ở 2 nơi:** modal sửa tool (từ T-107) và modal phân quyền. Cả hai cùng sửa một cột. Nếu Tech Lead muốn chỉ giữ ở modal phân quyền thì tôi bỏ ở modal sửa tool.
- **Thời gian tải danh sách:** API danh sách gọi directory. Lần đầu trong giờ mà Viindoo treo thì có thể chờ tới khoảng 10 giây (timeout); những lần sau lấy từ cache.
- **Stash có từ trước:** `stash@{0}` chứa sửa lạ trong `001_Init.sql` (đã báo ở T-106), vẫn chờ PM quyết.

## Vòng sửa (theo `.team/reports/T-108-techlead.md`, CHANGES_REQUESTED)
Các commit sửa nằm trên `feat/T-108-tool-access`, nối tiếp sau `32c0300` (commit docs của PM):

| Finding | Commit | Cách xử lý | Test |
|---|---|---|---|
| 1 (major) | `5d9dff6 fix: keep the public flag only in the permission editor` | Bỏ `IsPublic` khỏi `ToolRequest` (cả `Values`) và bỏ dòng `tool.IsPublic = ...` trong `Apply`. Bỏ công tắc `tl-public` khỏi modal sửa tool và khỏi `tools.js`. Tool mới tạo mặc định **không** công khai. Cờ này giờ chỉ đổi được qua `POST api/{id}/access`. | Thêm `Tool_form_cannot_change_the_public_flag`: tạo tool có gửi `isPublic = true` thì vẫn không công khai; bật qua API phân quyền, rồi sửa tool với `isPublic = false` thì cờ vẫn là `true`; trang không còn `tl-public`, vẫn có `tl-access-public`. Các test cần tool công khai (`CreateAsync`, test XSS) giờ bật cờ qua API phân quyền. Test thời gian đổi thành `CreatedAt <= UpdatedAt`, vì bật công khai sẽ cập nhật `UpdatedAt`. |
| 2 (minor) | `3c78492 fix: report concurrent permission saves instead of failing` | `SaveAccess` bắt `DbUpdateException` và trả `{ success:false, error:"Phân quyền vừa được người khác thay đổi, tải lại và thử lại." }`. Toàn bộ thay đổi nằm trong 1 `SaveChanges`, nên không có gì được lưu. | Thêm `ToolAccessConcurrencyTests`: một EF `SaveChangesInterceptor` ném `DbUpdateException` đúng 1 lần để giả lập admin khác chèn trước. Kết quả: trả 200 kèm thông báo trên; `IsPublic` và các quyền trong DB không đổi. |
| 3 (nit) | không đổi | Test `Invalid_new_code_is_refused_and_nothing_changes` đã kiểm: lưu có mục sai thì DB và `IsPublic` giữ nguyên. Lỗi xảy ra lúc `SaveChanges` thì có test của finding 2 ở trên. | |
| 4 (nit) | không đổi | Tech Lead đã chấp nhận. | |

### Rebase chuỗi phía sau
- Chạy `git rebase --autostash --update-refs feat/T-108-tool-access` từ `feat/T-113-portal-i18n`. Chuỗi là T-108 → T-115 → T-113, nên `feat/T-115-admin-ui-fix` được cập nhật tự động.
  - Hash mới của T-115: `2aff283`, `bdd40ba`. Report T-115 đang ghi hash cũ.
- Có conflict ở commit i18n của T-113, vì cả hai bên cùng sửa `ToolRequests.cs`, `ToolsController.cs`, `Index.cshtml` và `tools.js`. Đã gộp: giữ bản bỏ `IsPublic` và bắt `DbUpdateException`, đồng thời giữ i18n và các trường EN. Thông báo lỗi đồng thời được chuyển thành key resource `Access.Err.Concurrent`.
- Lúc đang rebase, PM sửa `.team/decisions.md` (thêm D29). Tôi sao bản mới nhất ra scratchpad, hoàn tất rebase, rồi ghi lại đúng bản đó. **Không commit** file của PM. `.team/board.md` được autostash trả lại nguyên vẹn.

### Kết quả kiểm tra vòng sửa
- Kiểm trong worktree tạm, đã xoá sau khi xong.
- `feat/T-108-tool-access` (HEAD `3c78492`):
  - `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
  - `dotnet test`: `Passed! - Failed: 0, Passed: 296, Skipped: 0, Total: 296`. Có thêm 2 test so với 294.
  - `dotnet format --verify-no-changes`: exit 0
- `feat/T-115-admin-ui-fix` (HEAD `bdd40ba`):
  - Build `-warnaserror` sạch.
  - Test `Passed! - Failed: 0, Passed: 299, Skipped: 0, Total: 299`.
  - Format exit 0.
- Build `-warnaserror` từng commit `5d9dff6`, `3c78492`, `2aff283`, `bdd40ba`: tất cả `Build succeeded`.
