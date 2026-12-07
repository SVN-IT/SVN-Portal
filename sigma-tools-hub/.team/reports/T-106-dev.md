# T-106 — dev — DONE

## Đã làm
Branch `feat/T-106-admin-auth`, tách từ `feat/T-105-portal-grid`. Có 3 commit, chưa push:
- `8cb8f20 feat: add AdminAuth with config super admins and hashed DB admins`
- `a4df84d feat: add admin login, logout and password change pages`
- `e966e2e test: cover admin login, throttle, G5 rules and session invalidation`

### `Features/Account/SuperAdminOptions.cs`
- Đọc `Hub:SuperAdmins[i]:EmployeeCode / :Password` qua `IOptionsMonitor`, nên sửa config không cần restart (ADR-004).
- `ValidEntries()`:
  - Mã chuẩn hoá về `SVN####`, chấp nhận `svn 0906` hay `0906`.
  - **Bỏ qua entry có mã rỗng, mã sai dạng hoặc mật khẩu rỗng** (T-101 finding 4).
  - Mã khai trùng thì lấy entry đầu tiên.

### `Features/Account/AdminAuth.cs`: mọi logic đăng nhập admin nằm ở đây
- `SignInAsync(code, password)`, theo đúng thứ tự trong ADR-004:
  1. **Throttle** theo key `(IP, mã)`. Bị khoá thì trả `Throttled`, kể cả khi mật khẩu đúng.
  2. **Mã có trong config:** chỉ so với mật khẩu trong config (AC-39). So bằng `CryptographicOperations.FixedTimeEquals` trên SHA-256 của 2 chuỗi, để không lộ độ dài.
     Super admin không phụ thuộc Viindoo (AC-48). Tên lấy từ Viindoo nếu đọc được, không thì dùng mã.
  3. **Admin DB:** dùng `PasswordHasher<HubAdmin>` (PBKDF2, có salt). Mã không có trong DB thì vẫn verify với một hash giả, để thời gian phản hồi gần giống trường hợp sai mật khẩu.
     Hash cần nâng cấp (`SuccessRehashNeeded`) thì băm lại nhưng **không** đổi stamp.
  4. **G5:** Viindoo đọc được mà mã không còn active thì báo "Sai mã hoặc mật khẩu" và giữ bản ghi trong DB (AC-46). Viindoo không đọc được thì vẫn cho vào (AC-47).
  5. Sai thì ghi vào throttle. Đúng thì xoá bộ đếm và cấp cookie với claim `code`, `name`, `is_super`, `stamp`. Stamp lấy `PasswordChangedAt.Ticks`; super admin để rỗng.
- `ThrottlePolicy` cho admin: 5 lần sai trong **15 phút** thì khoá 5 phút (D18, AC-19). Chỉ dùng IP kết nối trực tiếp (PM-6).
- `ConfigureCookie`: chuyển từ Program.cs vào đây.
  - Cookie `HubAdmin`: HttpOnly, SameSite=Lax, 8 giờ sliding, cookie phiên (không persistent), `TimeProvider = HubClock`. Gọi XHR thì trả 401.
  - `OnValidatePrincipal`:
    - Super admin: mã phải còn trong config, đọc live qua `IOptionsMonitor`.
    - Admin DB: bản ghi phải còn và stamp phải khớp.
    - Không đạt thì `RejectPrincipal` và `SignOut`. Nhờ vậy admin bị xoá, đổi mật khẩu, hoặc bị gỡ khỏi config sẽ bị đá ra ở request kế tiếp (AC-34).
- `ChangePasswordAsync`:
  - Chỉ admin DB được đổi. Super admin, hoặc mã nằm trong config, bị từ chối (AC-38).
  - Phải nhập đúng mật khẩu cũ; mật khẩu mới ≥ 8 ký tự.
  - Đổi xong thì cấp lại cookie với stamp mới cho phiên hiện tại. Các phiên khác của admin đó bị đá ra (AC-37).
- `SetPassword(admin, password)` là public, để T-109 dùng lại khi thêm admin hoặc đặt lại mật khẩu.
  Hàm đảm bảo stamp luôn thay đổi, kể cả khi 2 lần đổi rơi vào cùng một tick.

### `AccountController` + view
- `GET /admin`: yêu cầu đăng nhập, chuyển tới `~/admin/tools`. Trang đích này thuộc T-107, nên hiện tại vẫn 404.
- `GET/POST /admin/account/login`: có antiforgery.
  - Chỉ có 2 thông báo lỗi: "Sai mã hoặc mật khẩu" (AC-18) và "Thử lại sau ít phút".
  - Điền lại mã đã nhập, không điền lại mật khẩu.
  - `returnUrl` chỉ nhận đường dẫn local (`Url.IsLocalUrl`), để chặn open redirect.
  - Đã đăng nhập mà vào trang login thì chuyển đi luôn.
- `POST /admin/account/logout`: có antiforgery, chỉ xoá cookie (AC-45, PM-4).
- `GET/POST /admin/account/password`:
  - Form có 3 ô: mật khẩu cũ, mật khẩu mới, nhập lại. Lỗi hiện bằng tiếng Việt.
  - Super admin chỉ thấy ghi chú "đổi trong cấu hình trên server", không có form.
- `_Layout`: tên admin ở cuối sidebar là link sang trang Đổi mật khẩu. Nút Thoát đã có từ T-101.

### HubFactory (điều kiện bắt buộc của task)
- Việc gỡ `appsettings*.json` của máy dev đã làm ở T-105 (commit `cfc13b9`) và có test.
- Task này thêm super admin in-memory `SVN0901` qua `UseSetting`.
  Test `Machine_appsettings_files_are_not_loaded` kiểm: chỉ có entry `[0]` lấy từ `HubFactory`, entry `[1]` là null (máy dev không chen thêm entry nào vào).

## File thay đổi
- `src/SigmaHub.Web/Features/Account/`: `AdminAuth.cs`, `SuperAdminOptions.cs`, `ChangePassword.cshtml` (mới); `AccountController.cs`, `Login.cshtml`
- `src/SigmaHub.Web/Program.cs`: scheme admin gọi `AdminAuth.ConfigureCookie`; đăng ký `SuperAdminOptions`, `IPasswordHasher<HubAdmin>`, `AdminAuth`
- `src/SigmaHub.Web/Shared/_Layout.cshtml`: link Đổi mật khẩu
- `tests/SigmaHub.Tests/`: `AdminAuthTests.cs`, `SuperAdminOptionsTests.cs` (mới); `HubFactory.cs`, `SmokeTests.cs`

Không thêm dependency: `PasswordHasher<T>` có sẵn trong shared framework ASP.NET Core.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`, chạy 3 lần: `Passed! - Failed: 0, Passed: 203, Skipped: 0, Total: 203`, khoảng 8–9 giây. Thời gian tăng là do băm PBKDF2. T-106 có 30 test mới.
- `dotnet format --verify-no-changes`:
  - Lần đầu **fail**: lỗi WHITESPACE ở `AdminAuthTests.cs`.
  - Đã chạy `dotnet format` để sửa. Chạy lại thì exit 0, test vẫn pass.
- Chạy app thật, super admin truyền qua biến môi trường tạm (không ghi vào file), dùng curl:
  - Sai mật khẩu: 200, ở lại form.
  - Đúng mật khẩu: 302 về `/admin`. `/admin` trả 302 về `/admin/tools`.
  - Trang đổi mật khẩu của super admin hiện ghi chú.
  - Log server không chứa mật khẩu (grep ra 0 dòng).
- Test theo AC:
  - **AC-16:** vào `/admin` khi chưa đăng nhập thì chuyển về login kèm `ReturnUrl`. Gọi XHR thì trả 401.
  - **AC-17:** đăng nhập được bằng super admin (config) và admin DB. Mã nhập dạng `0901` hay `svn 0910` đều được.
  - **AC-18:** cùng một thông báo cho 5 trường hợp: sai mật khẩu super admin, mã không phải admin, sai mật khẩu admin DB, để trống, mã có mật khẩu rỗng trong config.
  - **AC-19:**
    - 5 lần sai thì bị khoá; mật khẩu đúng cũng bị chặn.
    - Mã khác cùng IP không bị khoá.
    - Sau 5 phút 1 giây thì vào được. Đăng nhập đúng thì reset bộ đếm.
  - **AC-34:**
    - Xoá admin DB thì phiên đang mở bị đá ở request kế tiếp, và không đăng nhập lại được.
    - Gỡ super admin khỏi config thì bị đá ngay, không cần restart.
  - **AC-37:**
    - Đổi mật khẩu xong: phiên hiện tại vẫn còn, phiên thứ hai bị đá; mật khẩu cũ hết dùng được, mật khẩu mới dùng được.
    - Báo lỗi đúng khi mật khẩu cũ sai, mật khẩu mới ngắn, hoặc nhập lại không khớp.
  - **AC-38:** super admin không có form đổi mật khẩu. POST thẳng vào cũng bị từ chối, mật khẩu config vẫn dùng được.
  - **AC-39:** mã vừa có trong config vừa có trong DB: mật khẩu DB bị từ chối, mật khẩu config được nhận.
  - **AC-45:** đăng xuất thì về trang login, và `/admin` lại đòi đăng nhập.
  - **AC-46, AC-47, AC-48:** admin DB đã nghỉ bị từ chối và vẫn còn trong DB. Viindoo lỗi thì admin DB vẫn vào được. Super admin vào được kể cả khi Viindoo lỗi hoặc Viindoo không biết mã đó.
  - Bảo mật:
    - Hash dạng Identity v3 (`AQAAAA…`) và không chứa mật khẩu gốc.
    - `returnUrl` ngoài site (`https://evil…`, `//evil…`) bị đổi về `/admin`.
    - Login thiếu token antiforgery thì trả 400.
    - Phiên hết hạn sau 8 giờ không dùng.
  - `SuperAdminOptions.ValidEntries` có unit test với 7 entry: rỗng, mật khẩu rỗng, mã rỗng, mã sai dạng, mã cần chuẩn hoá, mã trùng, null.

## Hướng dẫn QA
```fish
cd ~/work/sigma-tools-hub; git checkout feat/T-106-admin-auth
dotnet test
# Super admin cho máy mình: điền Hub:SuperAdmins[0] trong src/SigmaHub.Web/appsettings.json (gitignore), ví dụ mã SVN0901 + một mật khẩu tự đặt
cd src/SigmaHub.Web; dotnet run --launch-profile http   # http://localhost:5138/admin
```
- `/admin` khi chưa đăng nhập thì chuyển sang trang login. Đăng nhập đúng thì về `/admin/tools`; trang này **hiện vẫn 404** cho tới khi có T-107.
- Sai mật khẩu 5 lần thì lần thứ 6 báo "Thử lại sau ít phút".
- Admin DB chưa tạo được qua giao diện (T-109). Muốn thử admin DB lúc này thì phải tự thêm bản ghi `Hub_Admin` vào `hub-dev.db` với hash sinh bằng `PasswordHasher`. Phần này đã có test tự động bao phủ.

## Câu hỏi / rủi ro / việc còn lại
- **Cửa sổ đếm 15 phút** cho throttle admin do tôi chọn. D18 chỉ nói "sai 5 lần thì khoá 5 phút", không nói đếm trong bao lâu.
  Nếu đếm trong 5 phút thì kẻ dò có thể thử 4 lần mỗi 5 phút mà không bao giờ bị khoá. Đề xuất Tech Lead xác nhận.
- **Landing sau đăng nhập** là `/admin/tools`, còn 404 tới T-107. Đã ghi rõ cho QA.
- **Kiểm "còn active" ở G5 chỉ áp dụng lúc đăng nhập** (AC-46). Admin DB đang có phiên thì không bị đá khi vừa nghỉ việc trên Viindoo; phiên hết hạn sau tối đa 8 giờ không dùng.
  REQ không yêu cầu kiểm lại mỗi request. Muốn làm thì chỉ cần thêm 1 dòng trong `IsStillValidAsync`, Tech Lead quyết định.
- **Tên hiển thị của admin** lấy từ Viindoo lúc đăng nhập; Viindoo lỗi thì dùng `Hub_Admin.Name`, super admin thì dùng mã.

## Vòng sửa (theo `.team/reports/T-106-techlead.md`, CHANGES_REQUESTED)
Các commit sửa nằm trên `feat/T-106-admin-auth`, nối tiếp sau `e966e2e`, mỗi finding một commit kèm test:

| Finding | Commit | Cách xử lý | Test mới |
|---|---|---|---|
| 1 (major) | `f0d32b9 fix: invalidate super admin sessions when the config password changes` | Stamp của super admin = 16 ký tự hex đầu của `SHA256(mật khẩu config)` (`AdminAuth.SuperStamp`). Gán lúc đăng nhập, và `IsStillValidAsync` so lại với `ValidEntries()` hiện tại. Đổi mật khẩu trong config thì phiên cũ bị đá ở request kế tiếp. | `Super_admin_password_changed_in_config_signs_out_old_sessions` (phiên cũ bị đá; mật khẩu cũ bị từ chối; mật khẩu mới vào được), `Super_stamp_is_a_short_digest_not_the_password` |
| 2 (major) | `36d3eb3 fix: sign out DB admins who are no longer active on Viindoo` | Nhánh admin DB của `IsStillValidAsync`: sau khi kiểm stamp thì `FindAsync(code)`, trả về `!available \|\| employee != null`. Dữ liệu lấy từ cache 1 giờ nên không phát sinh lời gọi Viindoo mới. | `Db_admin_leaving_viindoo_is_signed_out_on_next_request` (bản ghi vẫn còn trong DB), `Db_admin_session_survives_when_viindoo_cannot_be_read` |
| 3 (minor) | `33726b2 fix: throttle wrong current password on admin password change` | Sai mật khẩu hiện tại thì `RecordFailure` với key `(IP, mã)`, dùng chung bộ đếm với form login. Đang bị khoá thì trả `ChangePasswordStatus.Throttled` và hiện "Thử lại sau ít phút". | `Wrong_current_password_is_throttled_on_change_password` (5 lần sai thì bị khoá, kể cả mật khẩu đúng; login cùng mã cũng bị khoá; sau 5 phút thì vào lại được) |
| 4, 5 (nit) | `29722f1 fix: even out super admin timing and bound throttle keys` | (4) Nhánh super admin chạy thêm `VerifyHashedPassword(DummyHash)` và bỏ kết quả. (5) Mã sai định dạng dùng chung key `admin:<ip>:invalid`. | `Malformed_codes_share_one_throttle_key_per_ip`. Finding 4 không có test, vì test đo thời gian dễ chập chờn. Tôi đã đọc lại code để kiểm. |

Thêm: `ThrottleKey` vẫn để `private` như cũ.

### Kết quả kiểm tra vòng sửa
- `feat/T-106-admin-auth` (HEAD `29722f1`):
  - `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
  - `dotnet test`: `Passed! - Failed: 0, Passed: 209, Skipped: 0, Total: 209`. Tăng 6 so với 203 trước khi sửa.
  - `dotnet format --verify-no-changes`: exit 0
- Rebase `feat/T-107-tool-crud` lên `feat/T-106-admin-auth` mới: không có conflict. HEAD mới là `f2522f1`, với 4 commit T-107 là `37af78e`, `734cabc`, `8196e79`, `f2522f1`.
  - `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
  - `dotnet test`, chạy 2 lần: `Passed! - Failed: 0, Passed: 259, Skipped: 0, Total: 259`
  - `dotnet format --verify-no-changes`: exit 0
- Đã build `-warnaserror` từng commit, từ `f0d32b9` tới `f2522f1` (8 commit), trong worktree tạm: tất cả `Build succeeded`. Worktree đã được xoá.
- Mã hash của các commit T-107 trong `.team/reports/T-107-dev.md` là hash **trước** khi rebase. Hash mới ghi ở trên.
- Thư mục chính đang ở `feat/T-107-tool-crud`.

### Phát hiện khi làm
- Lúc bắt đầu vòng sửa, thư mục chính (đang ở `feat/T-107-tool-crud`) có một thay đổi **không phải do tôi làm**: `db/scripts/001_Init.sql`, tên ràng buộc bị đổi từ `FK_Hub_ToolAccess_Hub_Tool_ToolId` thành `FK_Hub_ToolArccess_Hub_Tool_ToolId`. File được sửa lúc 10:13 ngày 28/11.
- Trông như gõ nhầm. Nếu giữ thì script sẽ lệch tên so với migration.
- Tôi **không xoá** thay đổi này mà cất vào `git stash` (`stash@{0}`, có ghi chú) để switch được branch.
- Đề xuất PM hỏi agent nào đã sửa file. Nếu đúng là nhầm thì chạy `git stash drop stash@{0}`; nếu cố ý thì cần trao đổi lại, vì script đã giao cho user không được sửa.
