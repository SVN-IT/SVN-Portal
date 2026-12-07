# T-101 — dev — DONE

## Đã làm
- Branch `feat/T-101-skeleton` (tách từ `main` chưa có commit). 5 commit, chưa push, chưa merge:
  - `fe94c1a chore: scaffold SigmaHub solution, projects and example config`
  - `b714c40 chore: add Vuexy theme assets copied from toast-sigma`
  - `cc65122 feat: add Program setup, HubClock, HubDbContext and short DevSqlite`
  - `e3521b8 feat: add admin and portal layouts with placeholder pages`
  - `6cca5b9 test: add smoke, HubClock, DevSqlite and project layout tests`
- Không commit `CLAUDE.md`, `.team/`, `docs/` (để PM lo). Có commit `.gitignore` vì AC của task yêu cầu sửa file này.
- `SigmaHub.sln` gồm `src/SigmaHub.Web` (net8.0, Nullable, ImplicitUsings) và `tests/SigmaHub.Tests` (xUnit).
- `Program.cs` dựng theo toast:
  - `HubClock.Use(Hub:TimeZone)`.
  - EF chọn SQLite khi có `ConnectionStrings:HubSqlite`, còn không thì SQL Server `ConnectionStrings:Hub`, history table `Hub__EFMigrationsHistory` (dbo).
  - Data Protection giống toast: `SetApplicationName("SigmaHub")`, khoá ở `Hub:DataProtectionKeysDir`. Mặc định Windows là `C:\ProgramData\SigmaHub\DataProtection-Keys` (DPAPI máy), máy khác là `<app>/keys`.
  - Cookie `HubAdmin`: `LoginPath=/admin/account/login` (tương đối với PathBase), 8 giờ sliding, XHR thì trả 401.
  - View location theo feature (`/Features/{1}/{0}.cshtml`, `/Shared/{0}.cshtml`). Endpoint `/error`.
- `Data/`:
  - `HubClock`: `Now`, `UtcNow`, `FromUtc`, `Use`. Có thêm `Freeze(...)` để test đặt giờ (overview §11).
  - `HubDbContext` rỗng; entity để T-102 thêm.
  - `DesignTimeDbContextFactory` luôn sinh cho SQL Server.
  - `DevSqlite` rút gọn (ADR-001): so hash cấu trúc với `<db>.schema`. Khác thì đổi tên file cũ thành `.bak-<giờ VN>` rồi tạo lại, không chép dữ liệu. Giữ 5 bản sao lưu.
- `Shared/`:
  - `_Layout.cshtml` là layout admin, có `menuItems`. `ViewData["NoMenu"]=true` thì ẩn sidebar.
  - `_PortalLayout.cshtml` là layout trang chính, không có sidebar.
  - Có thêm `_VuexyHead.cshtml` và `_VuexyScripts.cshtml`.
  - Mọi link dùng `~/` hoặc `Url.Content`. `<body>` có `data-base` và `data-layout`.
- Trang placeholder:
  - `GET /` (`Features/Portal`) dùng `_PortalLayout`.
  - `GET /admin/account/login` (`Features/Account`) dùng `_Layout` với NoMenu. Form đã có antiforgery, nhưng POST login làm ở T-106.
- `wwwroot/themes/vuexy` chép nguyên từ toast (30 file, 9.8M). `wwwroot/css/site.css` để tối thiểu.
- `appsettings.example.json` có đủ key ở overview §9, giá trị secret để rỗng, `HubSqlite=Data Source=hub-dev.db`, kèm comment hướng dẫn.
  Đã tạo `src/SigmaHub.Web/appsettings.json` cục bộ, chép từ example: SQLite, không có secret. File này đã gitignore và không commit.
- `.gitignore` thêm `publish/`, `*.zip`, `src/SigmaHub.Web/appsettings.json`, `src/SigmaHub.Web/appsettings.json.bak-*`, `*.db.schema`, `*.db.bak-*`.
- **D17:** csproj không đặt `CopyToPublishDirectory=Never`, nên `appsettings.json` được publish theo app như toast. Đã kiểm bằng `dotnet publish`.
  Lưu ý: AC trong bảng T-002 vẫn ghi "appsettings.json không vào thư mục publish". Tôi làm theo D17 và docs đã cập nhật (ADR-001, conventions §9).

## File thay đổi
- `.gitignore`, `SigmaHub.sln`
- `src/SigmaHub.Web/`: `SigmaHub.Web.csproj`, `Program.cs`, `_ViewImports.cshtml`, `_ViewStart.cshtml`, `appsettings.example.json`, `Properties/launchSettings.json` (http://localhost:5138)
- `src/SigmaHub.Web/Data/`: `HubClock.cs`, `HubDbContext.cs`, `DesignTimeDbContextFactory.cs`, `DevSqlite.cs`
- `src/SigmaHub.Web/Features/Portal/`: `PortalController.cs`, `Index.cshtml`
- `src/SigmaHub.Web/Features/Account/`: `AccountController.cs`, `Login.cshtml`
- `src/SigmaHub.Web/Shared/`: `_Layout.cshtml`, `_PortalLayout.cshtml`, `_VuexyHead.cshtml`, `_VuexyScripts.cshtml`
- `src/SigmaHub.Web/wwwroot/css/site.css`, `src/SigmaHub.Web/wwwroot/themes/vuexy/**` (chép từ toast)
- `tests/SigmaHub.Tests/`: `SigmaHub.Tests.csproj`, `GlobalUsings.cs`, `HubFactory.cs`, `SmokeTests.cs`, `HubClockTests.cs`, `DevSqliteTests.cs`, `ProjectLayoutTests.cs`
- Không commit: `src/SigmaHub.Web/appsettings.json`, `hub-dev.db*`, `keys/` (đều đã gitignore)

Dependency: chỉ dùng các package đã chốt ở overview §1 (EF Core SqlServer, Sqlite, Design 8.0.11). Project test dùng bộ giống toast (Mvc.Testing 8.0.11, xUnit 2.4.2, Test.Sdk 17.6.0, coverlet 6.0.0). Không thêm package mới.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `Build succeeded. 0 Warning(s) 0 Error(s)`
- `dotnet test`: `Passed! - Failed: 0, Passed: 31, Skipped: 0, Total: 31`
- `dotnet format --verify-no-changes`: exit 0
- `dotnet publish src/SigmaHub.Web -c Release -o <scratchpad>/publish-t101`: thư mục publish có `appsettings.json`, `appsettings.example.json` và `wwwroot/themes/vuexy` (đúng D17). Thư mục publish nằm ngoài repo.
- Chạy app thật (`dotnet run --launch-profile http`, appsettings.json dev) rồi curl:
  - `/` → 200, `/admin/account/login` → 200, `/themes/vuexy/vendor/css/core.css` → 200.
  - `/admin` → 404. Đây là kết quả đúng ở task này vì route `/admin` thuộc T-106/T-107.
  - App tự tạo `hub-dev.db`, `hub-dev.db.schema` và `keys/`, đều đã gitignore.
- Các test tương ứng AC:
  - `/` render layout portal, không có sidebar.
  - Trang login render layout admin, không có menu, có antiforgery.
  - Link không còn `~/`.
  - Dưới sub-path `/hub` (PathBase), link CSS và `data-base` đều có `/hub/`.
  - CSS và JS Vuexy và `site.css` trả 200.
  - Không có `Controllers/`, `Views/`, `Areas/`.
  - `.gitignore` có đủ luật.
  - File example có đủ key, secret để rỗng.
  - `HubFactory` dùng SQLite tạm, không dùng file của máy.
  - `HubClock`: múi VN, `FromUtc`, `Freeze`, tên Windows, tên sai thì báo lỗi.
  - `DevSqlite`: tạo mới; giữ nguyên khi cấu trúc không đổi; cấu trúc đổi hoặc thiếu `.schema` thì backup rồi tạo lại; chỉ giữ 5 bản sao lưu.

## Hướng dẫn QA
```fish
cd ~/work/sigma-tools-hub
git checkout feat/T-101-skeleton
cp src/SigmaHub.Web/appsettings.example.json src/SigmaHub.Web/appsettings.json   # nếu chưa có
dotnet build; dotnet test; dotnet format --verify-no-changes
cd src/SigmaHub.Web; dotnet run --launch-profile http
```
- Mở http://localhost:5138/: phải thấy thanh trên "Sigma Hub" và không có sidebar.
- Mở http://localhost:5138/admin/account/login: phải thấy card đăng nhập Vuexy và không có menu. Nút Đăng nhập chưa xử lý (T-106).
- DevTools: không có request CSS/JS nào bị 404.
- `dotnet publish src/SigmaHub.Web -o /tmp/hub-pub` rồi kiểm có `appsettings.json` (D17). Không publish vào trong repo.

## Câu hỏi / rủi ro / việc còn lại
- AC "appsettings.json không vào thư mục publish" (bảng task trong `T-002-techlead.md`) đã lỗi thời so với D17. Đề xuất PM hoặc Tech Lead sửa dòng đó.
- File `appsettings.example.json` cũng vào thư mục publish (mặc định của SDK). Không có secret, và có ích khi dựng server lần đầu. Nếu muốn loại ra thì báo tôi.
- Scheme `HubEmployee` chưa đăng ký. Theo ADR-005, cấu hình nằm trong `EmployeeAuth.ConfigureCookie` (T-104). Hằng `"HubAdmin"` hiện để trong Program.cs; T-106 có thể chuyển vào `AdminAuth`.
- Menu admin có sẵn link `~/admin/tools` và `~/admin/admins`. Các route này đến T-107/T-109 mới có.
- Font Public Sans tải từ Google Fonts giống toast. Máy xưởng không có internet thì sẽ dùng font dự phòng. Vuexy và icon đều phục vụ cục bộ.
