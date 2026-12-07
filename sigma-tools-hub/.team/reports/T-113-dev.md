# T-113 — dev — DONE

## Đã làm
Branch `feat/T-113-portal-i18n`, tách từ `feat/T-115-admin-ui-fix`. Branch đã được rebase lên bản sửa T-108, chi tiết ở mục "Vòng sửa" trong `T-108-dev.md`. Có 4 commit, chưa push.

Đã kiểm trong worktree tạm: **từng commit đều build `-warnaserror` được và test pass**.
- `e3438c8 feat: add vi/en localization infrastructure and language switch`: 299 test pass
- `6cbd5fb feat: add optional English tool name and group with script 002`: 306 test pass
- `dc0532d feat: translate admin and portal and redesign the main page`: 338 test pass
- `12a069a docs: add T-113 screenshots (demo data only)`: 338 test pass

Commit chỉ `git add` đúng file code của tôi, cộng ảnh chụp mà task yêu cầu đặt trong `docs/qa/screenshots/T-113/`. Không đụng `.team/`, `CLAUDE.md`.

Lưu ý quy trình: lúc nhận yêu cầu sửa T-108 thì T-113 đang làm dở. Tôi commit phần đang có lên branch T-113, sửa T-108, rebase cả chuỗi, rồi mới làm tiếp T-113. Cuối cùng tôi gom và sắp lại commit T-113 để từng commit đều build và test được.

### 1. Đa ngôn ngữ theo ADR-006
ADR-006 vẫn ghi trạng thái "Đề xuất (chờ GATE 2)". Tôi làm theo vì PM đã giao task.

- **Culture** (`Shared/HubCulture.cs`, `Program.cs`):
  - `AddLocalization(ResourcesPath = "Shared/Resources")`, `UseRequestLocalization` đặt sau `UseStaticFiles`.
  - Hỗ trợ `vi` và `en`, mặc định `vi`. **Chỉ dùng `CookieRequestCultureProvider`**: không đọc `Accept-Language`, không đọc query string.
- **`POST /culture`** (`Features/Culture/CultureController.cs`):
  - `[AllowAnonymous]` và antiforgery. `culture` ngoài whitelist thì trả 400 và không ghi cookie.
  - Cookie `.AspNetCore.Culture`: hết hạn sau 1 năm, `Path = PathBase` hoặc `/`, `SameSite=Lax`, `HttpOnly`, `Secure` theo request, `IsEssential`.
  - Chỉ redirect tới URL local, nên `https://…`, `//…`, `/\…` đều về `~/`.
- **Nút VI | EN** (`Shared/_LanguageSwitch.cshtml`): form POST nhỏ, có `aria-pressed`. Đặt ở thanh trên của trang chính, góc trên khu nội dung admin, và trang login.
  `<html lang>` lấy theo culture hiện tại.
- **Resource:**
  - Một cặp file `Shared/Resources/SharedResource.resx` (vi, neutral) và `SharedResource.en.resx`, gồm **167 key** đặt tên dạng `Màn.Ý`.
  - Cả hai file được sinh từ một catalog duy nhất, nên luôn cùng bộ key.
  - Câu tiếng Việt giữ nguyên như trước, nên các test cũ và thói quen người dùng không đổi.
  - Tiếng Anh có số thì dùng dạng "Departments: 1", để tránh sai số ít/số nhiều.
- **Marker class:** `SharedResource` đặt trong file `Shared/Resources/SharedResourceMarker.cs`, namespace `SigmaHub.Web`.
  Khác ADR (ADR ghi namespace `SigmaHub.Web.Shared`, file `SharedResource.cs`), vì 2 lý do:
  1. Với `ResourcesPath`, localizer tìm tên `<root>.<path>.<tên kiểu tương đối với root>`. Đặt class trong `SigmaHub.Web.Shared` thì nó sẽ tìm `SigmaHub.Web.Shared.Resources.Shared.SharedResource`, sai tên.
  2. Nếu file `.cs` cùng tên nằm cạnh resx, MSBuild (quy ước DependentUpon) đặt tên resx theo class, nên `GetAllStrings` báo "No manifests exist".
  
  Đã ghi lý do vào comment trong file.
- **JS:**
  - Layout render `window.HubI18n`, chỉ gồm các key `Js.*` (`Shared/_I18nScript.cshtml`), đặt trước mọi file `js/*`.
  - `api.js` có `window.hubT(key, ...args)`: thay `{0}`, `{1}`; thiếu key thì trả lại chính key.
  - `portal.js`, `tools.js`, `confirm.js`, `api.js` không còn chuỗi tiếng Việt viết cứng.
- **Server:**
  - Validate trả `UserMessage(Key, Args)` (`Shared/UserMessage.cs`) thay cho câu chữ, để vẫn là hàm thuần test được. Controller dịch bằng `IStringLocalizer`.
  - TempData của portal lưu **key**, view dịch theo ngôn ngữ đang chọn.
  - `ToolPalette.Colors` đổi thành danh sách key; nhãn màu lấy từ `Color.<key>`.
  - Nhóm "Khác"/"Other" lấy từ `Group.Other`. Endpoint `/error` cũng được dịch.
- **Phạm vi đã dịch:** portal; login; đổi mật khẩu; layout admin (menu, nút Thoát); màn Tool (bảng, modal sửa, modal phân quyền, cảnh báo); toàn bộ lỗi JSON.
  **Không dịch:** log, exception nội bộ (`ViindooRpc`, `CachedDirectory`, `DevSqlite`, `HubClock`), dữ liệu người dùng và dữ liệu Viindoo.

### 2. `NameEn` / `GroupNameEn`
- Thêm 2 cột vào `Hub_Tool`: `nvarchar(100) NULL`, không backfill.
  - Migration `20261128070321_AddToolEnglishNames`.
  - Script `db/scripts/002_AddToolEnglishNames.sql`: sinh bằng `migrations script 20261128022323_Init --idempotent`, rồi sửa tay theo quy tắc toast (`USE [svn_pentaho]`, tên 3 phần, không có `sp_rename`/`[sys]`). **Không sửa `001_Init.sql`.**
  - **Thứ tự deploy: chạy 002 trước, deploy app sau.**
- `ToolRequest`:
  - Có thêm `NameEn` và `GroupNameEn`, được làm sạch như bản tiếng Việt (trim, NFC, bỏ ký tự vô hình; rỗng thì thành null), tối đa 100 ký tự.
  - Có nhóm EN mà không có nhóm VI thì báo lỗi `Tools.Err.GroupEnWithoutGroup`.
- **Fallback:** `ToolText.Pick(english, vi, en)`.
  - Đang ở EN và có tên EN thì dùng tên EN; còn lại dùng tên VI. Đang ở VI thì luôn dùng tên VI.
- **Gom nhóm** (`ToolVisibility.Group(tiles, english, otherLabel)`):
  - Khoá gom nhóm vẫn là nhóm tiếng Việt, nên số nhóm giống nhau ở cả hai ngôn ngữ.
  - Tên nhóm ở EN = `GroupNameEn` không rỗng đầu tiên theo thứ tự (SortOrder, Id); không có thì dùng tên VI.
  - Nhóm "Khác"/"Other" luôn ở cuối. Nhóm và tool sắp theo tên đang hiển thị, theo quy tắc so sánh của ngôn ngữ hiện tại.
- **Tìm kiếm:**
  - Tile có `data-name` (tên đang hiển thị) và `data-name-alt` (tên ở ngôn ngữ còn lại).
  - `portal.js` bỏ dấu rồi khớp trên cả hai, nên đang ở EN gõ "kế hoạch" vẫn ra, và ngược lại.
- **Admin:**
  - Thêm ô "Tên (EN)" và "Nhóm (EN)", có gợi ý "tuỳ chọn, trống thì dùng tiếng Việt" nằm dưới ô.
  - Bảng hiện tên EN và nhóm EN dạng chữ phụ dưới tên VI.
  - API danh sách và API chi tiết đều trả `nameEn` và `groupNameEn`.
- `DevSeed` có thêm tên và nhóm EN cho dữ liệu mẫu, để demo hai ngôn ngữ.

### 3. Trang chính làm lại (D25, trang dùng để show cho khách)
- **Thanh trên** (cố định khi cuộn, nền mờ nhẹ):
  - Logo "Sigma / Tools Hub".
  - Khi đã nhận diện: avatar chữ cái đầu, tên và mã NV (ẩn trên màn nhỏ), nút **Đổi người** màu cam (trên điện thoại chỉ còn icon).
  - Nút VI | EN.
- **Hero:**
  - Chưa nhận diện: tiêu đề, một câu giới thiệu, ô `SVN` + 4 số cỡ lớn, nút Xác nhận, và dòng "chưa nhập mã vẫn dùng được tool công khai".
  - Đã nhận diện: thu gọn thành **"Xin chào, <tên> · <phòng ban>"**, kèm số tool đang xem và nhắc tự thoát sau 10 phút.
- **Ô tìm kiếm lớn**, có gợi ý phím `/`:
  - `/` để vào ô tìm (trừ khi đang gõ trong ô khác).
  - **Enter mở kết quả đầu tiên ở tab mới.** Esc xoá từ khoá. ↓ chuyển sang tile đầu tiên.
- **Lưới tool:**
  - Mỗi nhóm là một card bo góc, có tiêu đề và **số lượng tool**. Số đếm cập nhật theo kết quả tìm.
  - Trên màn rộng các card xếp 2 cột, để nhóm ít tool không bị trống.
  - Tile: icon trắng trên nền màu, ô 64px bo góc; tên tối đa 2 dòng; hover nâng nhẹ; focus có viền rõ.
  - **Bàn phím:** dùng mũi tên trái/phải/lên/xuống để đi giữa các tile (theo số cột thực tế), có Home/End; ↑ ở hàng đầu thì quay lại ô tìm.
  - Có link "Tới ô tìm kiếm" cho người dùng bàn phím. Mỗi tile có chữ ẩn "(mở trong tab mới)".
- **Trạng thái:**
  - Trống, có lời nhắc khác nhau cho người chưa nhận diện và người đã nhận diện.
  - "Không tìm thấy tool".
  - Lỗi Viindoo: cảnh báo có icon.
  - Mã bị thu hồi, tự thoát: thông báo.
  - Lỗi mã: viền đỏ, câu lỗi nằm dưới ô.
- **Footer:** "© <năm> Sigma · Tools Hub" và "Phiên bản 1.0.0" (`<Version>` trong csproj).
- **Responsive:** điện thoại (390px), tablet, PC. Có `prefers-reduced-motion`.
- Chỉ dùng Vuexy, Tabler, CSS và JS thuần. **Không thêm thư viện.**

### 4. Lỗi phát hiện nhờ chụp màn hình (đã sửa)
- **Icon trong tile chỉ 20px**, ở cả trang chính lẫn admin, tồn tại từ T-105.
  Icon Vuexy là mask có kích thước theo `--bs-icon-size`, không ăn theo `font-size`. Mọi chỗ trong `site.css` đã đổi sang đặt `--bs-icon-size`.
- **Bảng admin không hiện tên EN.** `dotnet format` đã tách object ẩn danh thành nhiều dòng nên lệnh thay thế của tôi không khớp. Đã sửa và thêm test cho API danh sách.
- **Ô Select2 phòng ban không hiện placeholder**, vì Select2 khởi tạo trong modal đang ẩn. Đã sửa bằng CSS.
- **Dòng lỗi mã bị Vuexy viền như một ô nhập**, vì nằm trong `input-group`. Đã đưa ra ngoài và hiện bằng `d-block`.
- **Nhãn "Group (EN)" xuống dòng làm lệch 2 ô Group**, và **chữ "Sign out" bị xuống dòng** ở sidebar. Đã sửa.

## File thay đổi
- **Mới:**
  - `src/SigmaHub.Web/Shared/`: `HubCulture.cs`, `UserMessage.cs`, `_I18nScript.cshtml`, `_LanguageSwitch.cshtml`, `Resources/SharedResource.resx`, `Resources/SharedResource.en.resx`, `Resources/SharedResourceMarker.cs`
  - `src/SigmaHub.Web/Features/Culture/CultureController.cs`
  - `src/SigmaHub.Web/Data/Migrations/20261128070321_AddToolEnglishNames*.cs`
  - `db/scripts/002_AddToolEnglishNames.sql`
  - `tests/SigmaHub.Tests/`: `LocalizationTests.cs`, `ToolLanguageTests.cs`, `Res.cs`
  - `docs/qa/screenshots/T-113/*.png` (12 ảnh)
- **Sửa:**
  - `Program.cs`, `_ViewImports.cshtml`, `SigmaHub.Web.csproj` (`<Version>`), `Data/HubDbContext.cs`, `Data/DevSeed.cs`, snapshot migration
  - `Features/Portal/`: `PortalController.cs`, `PortalViewModel.cs`, `ToolVisibility.cs`, `Index.cshtml`
  - `Features/Tools/`: `Tool.cs`, `ToolRequests.cs`, `ToolAccessRequest.cs`, `ToolPalette.cs`, `ToolsController.cs`, `Index.cshtml`
  - `Features/Account/`: `AccountController.cs`, `Login.cshtml`, `ChangePassword.cshtml`
  - `Features/Viindoo/ViindooController.cs`
  - `Shared/`: `_Layout.cshtml`, `_PortalLayout.cshtml`, `_VuexyScripts.cshtml`
  - `wwwroot/css/site.css`, `wwwroot/js/`: `portal/portal.js`, `tools/tools.js`, `shared/api.js`, `shared/confirm.js`
  - Test cũ được cập nhật theo chữ ký mới: `AccessCheckTests`, `AdminAuthTests`, `DataModelTests`, `PortalGridTests`, `PortalTests`, `SqlScriptTests`, `ToolRequestTests`, `ToolVisibilityTests`, `ToolsAdminTests`

Không thêm dependency. Localization, resx và `IStringLocalizer` đều có sẵn trong shared framework.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`: `Passed! - Failed: 0, Passed: 338, Skipped: 0, Total: 338`. Có 39 test mới so với 299 của T-115.
- `dotnet format --verify-no-changes`: exit 0. Trước đó có lần fail whitespace và đã chạy `dotnet format` để sửa.
- `dotnet-ef migrations has-pending-model-changes`: `No changes have been made to the model since the last migration.`
- `node --check` cho `portal.js`, `tools.js`, `api.js`, `confirm.js`: OK.
- Quét `src/` và `tests/`: không có ký tự Cf hay Mn literal (0).
- **Test mới:**
  - **Resource:**
    - Hai file có cùng bộ key, không có giá trị rỗng, placeholder `{n}` khớp giữa hai bản.
    - Bản EN không còn câu tiếng Việt chưa dịch.
    - **Mọi key dùng trong code đều tồn tại.** Test quét `L[...]`, `l[...]`, `hubT(...)`, `new("...")` và các hằng key; có kiểm riêng `Color.*` và `Lang.*`.
  - **Culture:**
    - Không có cookie thì `lang="vi"`, kể cả khi gửi `Accept-Language: en` và `?culture=en`.
    - `POST /culture en`: có cookie đúng (expires, httponly, samesite=lax) và redirect về `returnUrl` local; sau đó trang chính và trang login ra tiếng Anh; đổi lại VI được.
    - `returnUrl` ngoài site hoặc rỗng thì về `/`. `fr`, `en-US`, chuỗi rỗng thì trả 400 và không có cookie. Thiếu antiforgery thì 400.
    - `HubI18n` có đúng các key `Js.*` theo từng ngôn ngữ.
    - `/error` được dịch.
  - **`ToolText` và `ToolVisibility`:**
    - Fallback tên với 4 trường hợp; tên ở ngôn ngữ còn lại dùng cho tìm chéo.
    - Cùng nhóm VI nhưng nhóm EN khác nhau thì vẫn **một nhóm**, và lấy nhóm EN đầu tiên.
    - "Other"/"Khác" luôn cuối. Thứ tự nhóm và tool theo tên hiển thị của từng ngôn ngữ.
  - **`ToolRequest`:** làm sạch trường EN, rỗng thành null; giới hạn độ dài; nhóm EN thiếu nhóm VI thì lỗi, có thông báo cả hai ngôn ngữ.
  - **Admin:**
    - Tạo và sửa lưu được `nameEn`/`groupNameEn`; API chi tiết **và API danh sách** đều trả về; xoá giá trị thì về null.
    - Lỗi API theo ngôn ngữ của admin. Trang admin ở EN hiện nhãn và màu tiếng Anh.
  - **Trang chính:**
    - Ở EN hiện tên EN; tool không có tên EN thì hiện tên VI; nhóm EN hiển thị đúng; có `data-name-alt`.
    - **Tên EN chứa HTML vẫn bị encode** (XSS).
    - Lời chào, lỗi mã và nhóm "Other" ở EN.
    - Số đếm của nhóm; footer có phiên bản và năm.
  - **Script và migration:** 002 thêm đúng 2 cột nullable, có guard idempotent, không UPDATE/DROP, không lặp lại Init; các script được đánh số theo thứ tự; model có 2 cột mới.
- **Chụp màn hình** bằng headless Chrome qua DevTools Protocol (extension Chrome vẫn chưa kết nối):
  - App chạy với **DB SQLite riêng trong scratchpad** (seed mẫu) và **một Viindoo giả chạy ở localhost**, chỉ có NV demo "Nguyễn Minh Anh" (SVN0902) do tôi đặt.
  - **Không có dữ liệu thật nào** trong ảnh (D28). Super admin tạm lấy từ env (`SVN0901`, mã test).
  - 12 ảnh trong `docs/qa/screenshots/T-113/`:
    - `portal-pc-vi`, `portal-pc-vi-signed-in`, `portal-pc-en-signed-in`
    - `portal-pc-vi-format-error`, `portal-pc-vi-not-found`, `portal-pc-vi-no-result`
    - `portal-mobile-vi`, `portal-mobile-en-signed-in`
    - `admin-login-pc-en`, `admin-tools-pc-en`, `admin-tool-modal-pc-en`, `admin-access-modal-pc-en`

## Hướng dẫn QA
```fish
cd ~/work/sigma-tools-hub; git checkout feat/T-113-portal-i18n
dotnet test
# Lưu ý: chạy app cần SQLite có cột mới. hub-dev.db cũ sẽ được DevSqlite sao lưu rồi tạo lại (dữ liệu cũ nằm trong file .bak-*)
cd src/SigmaHub.Web; dotnet run --launch-profile http
```
- **Mặc định tiếng Việt**, kể cả khi trình duyệt để tiếng Anh. Bấm EN thì toàn bộ chữ đổi, kể cả thông báo JS, modal xoá, Select2; F5 vẫn giữ EN; bấm VI thì về.
- **Trang chính:**
  - `/` để vào ô tìm, Enter mở tool đầu tiên ở tab mới.
  - Dùng mũi tên để đi giữa các tile, Tab để tới nút Đổi người.
  - Đang ở EN gõ tên tiếng Việt vẫn ra kết quả.
- **Admin:** nhập Tên (EN) và Nhóm (EN), rồi kiểm trang chính ở EN. Nhập Nhóm (EN) mà bỏ trống Nhóm thì phải báo lỗi.
- **Trước khi chạy trên SQL Server thật:** user chạy `db/scripts/002_AddToolEnglishNames.sql` trước khi deploy bản mới.

## Câu hỏi / rủi ro / việc còn lại
- **ADR-006 chưa có GATE 2.** Tôi làm theo bản Đề xuất vì PM đã giao task. Nếu user đổi ý (ví dụ chỉ dịch trang chính) thì phần dịch admin vẫn giữ được, không ảnh hưởng.
- **Sai khác so với ADR-006:** file và namespace của marker resource (lý do ở mục 1).
- **Thứ tự deploy:** phải chạy script 002 trước khi deploy app mới, nếu không sẽ lỗi `Invalid column name`. PM nên ghi vào README/T-110.
- **`hub-dev.db` trên máy dev** sẽ bị DevSqlite tạo lại vì model đổi, file cũ được giữ ở `.bak-*`. Tool do người khác thêm tay vào DB dev cũ (ví dụ "Twist", "Dashboard HomePage") cần nhập lại hoặc lấy từ file backup.
- **Dữ liệu demo trong ảnh** ("Nguyễn Minh Anh", phòng ban "Sản xuất / Line 1") là tên tôi tự đặt cho Viindoo giả, không phải dữ liệu từ Viindoo thật.
- **Hash commit T-115** đã đổi sau rebase: `2aff283`, `bdd40ba`. `T-115-dev.md` đang ghi hash cũ.
- **Script chụp màn hình** (CDP + Viindoo giả) nằm trong scratchpad, không commit. Nếu QA muốn dùng lại thì tôi đưa vào `tests/`, nhưng cần QA hoặc PM đồng ý.
