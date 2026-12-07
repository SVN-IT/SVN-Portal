# sigma-tools-hub — Conventions

Áp dụng cho mọi code trong repo. Theo khuôn toast-sigma, có vài điểm chỉnh (đánh dấu **≠ toast**).

## 1. Đặt tên
| Thứ | Quy ước | Ví dụ |
|---|---|---|
| Solution / project | `SigmaHub.sln`, `src/SigmaHub.Web`, `tests/SigmaHub.Tests` | |
| Namespace | `SigmaHub.Web.Features.<Feature>`, `SigmaHub.Web.Data` | `SigmaHub.Web.Features.Tools` |
| Feature folder | Danh từ PascalCase | `Portal`, `Tools`, `Admins`, `Account`, `Viindoo` |
| Controller | `<Feature>Controller`, primary constructor, `sealed` | `ToolsController(HubDbContext db)` |
| Entity | Danh từ số ít, đặt trong thư mục feature sở hữu nó | `Features/Tools/Tool.cs` |
| Request DTO | `<Thing>Request` | `ToolRequest`, `ToolAccessRequest` |
| Options | `<Thing>Options` + `const string Section` | `SuperAdminOptions.Section = "Hub"` |
| Bảng | `Hub_<Entity>`, tự gán trong `OnModelCreating` | `Hub_Tool`, `Hub_ToolAccess`, `Hub_Admin` |
| Migration history | `Hub__EFMigrationsHistory` (schema dbo) | |
| Route | chữ thường, gạch nối, attribute route | `[Route("admin/tools")]` |
| JS file | `wwwroot/js/<feature-kebab>/<feature-kebab>.js` | `js/tools/tools.js` |
| DOM id | tiền tố 2–3 chữ của màn + kebab | `tl-search`, `tl-modal` |
| Cookie | `HubEmployee`, `HubAdmin` | |

## 2. C#
- `net8.0`, `Nullable` và `ImplicitUsings` bật. Cảnh báo nullable phải xử lý hết, build không để warning mới.
- File-scoped namespace, primary constructor cho controller và service, `sealed` cho class không kế thừa.
- Async từ đầu tới cuối (`ToListAsync`, `SaveChangesAsync`). Không `.Result` hay `.Wait()`.
- Đọc dữ liệu dùng `AsNoTracking()`. Không có repository layer: controller hoặc service dùng `HubDbContext` trực tiếp.
- Logic có nhánh (phân quyền, validate, chuẩn hoá mã) tách thành hàm `static` thuần hoặc service nhỏ để unit test được. Controller chỉ điều phối.
- Lấy giờ hiện tại dùng `HubClock.Now`, **không dùng `DateTime.Now`** (giống toast).
- Validate ở server luôn (client chỉ để UX). Lỗi nghiệp vụ trả `Json(new { success = false, error = "<tiếng Việt>" })`. Lỗi hệ thống thì để middleware xử lý.
- Thông báo cho người dùng viết tiếng Việt. Comment giải thích lý do (vì sao) viết **tiếng Anh** (≠ toast, toast comment tiếng Việt), theo CLAUDE.md mục 6.
- Không thêm package NuGet nếu chưa được Tech Lead đồng ý.
- Format: `dotnet format` (mặc định .NET, indent 4 space). Lint = `dotnet build -warnaserror` cho code mới, cộng với `dotnet format --verify-no-changes`.

## 3. Razor (`.cshtml`)
- View đặt cạnh controller. Partial dùng chung đặt trong `Shared/` và có tiền tố `_`.
- Link dùng `~/`, `asp-*` hoặc `Url.Content`. **Không** hardcode `/` đầu (≠ toast, để chạy được dưới sub-path).
- Không dùng `Html.Raw` với dữ liệu người dùng. Truyền dữ liệu cho JS bằng `@Json.Serialize(...)` vào `window.<Page>` hoặc thuộc tính `data-*`.
- Form POST luôn có antiforgery: tag helper `<form>` tự sinh token, AJAX thì lấy từ `@Html.AntiForgeryToken()`.
- Menu admin là biến `menuItems` trong `Shared/_Layout.cshtml` (giống toast).
- Dùng class Vuexy và Bootstrap có sẵn. CSS riêng chỉ để ở `wwwroot/css/site.css`, màu lấy từ `var(--bs-*)`.

## 4. JavaScript
- Mỗi màn là 1 IIFE `(function () { 'use strict'; ... })();`, không dùng global trừ `window.<Page>` do view cấp.
- Gọi API qua helper `js/shared/api.js`, gửi kèm header `X-Requested-With: XMLHttpRequest` và `RequestVerificationToken`. Gặp 401 thì chuyển về trang login (giống toast).
- Thông báo dùng `notyf`, xác nhận xoá dùng SweetAlert2 có sẵn trong Vuexy.
  **Không dùng `alert()` hay `confirm()`.**
- Gán text bằng `textContent`. Chỉ dùng `innerHTML` với template đã escape.
- Không dùng framework, không bundler, không npm.
- Timer tự thoát (`portal.js`) tính theo mốc thời gian (`Date.now()` của lần thao tác cuối), không đếm `setInterval`, vì tab ẩn có thể bị trình duyệt treo timer. Hằng số 10 phút lấy từ `data-idle-seconds` do server render, không hardcode hai nơi.

## 5. Git
- Branch: `feat/T-xxx-<slug>` hoặc `fix/T-xxx-<slug>`, tách từ `main`. Commit theo Conventional Commits tiếng Anh (`feat: add tool CRUD api`).
- Mỗi PR hoặc branch chỉ làm 1 task. Không commit `*.db`, `keys/`, `logs/`, `appsettings.Production.json`, `bin/`, `obj/` (đã có trong `.gitignore`).
- Không commit thư mục `publish/` hay file zip (toast đang để lẫn trong repo, hub không làm vậy). Task skeleton phải thêm `publish/`, `*.zip` và `src/SigmaHub.Web/appsettings.json` vào `.gitignore` (D4).

## 6. Test
- Project `tests/SigmaHub.Tests`, xUnit, có `GlobalUsings.cs` (`global using Xunit;`).
- Tên test: `<Hành_vi>_<kết_quả>` bằng tiếng Anh snake case, giống toast (`Enter_with_unknown_code_shows_error`).
- Test không được gọi mạng thật: Viindoo luôn đi qua `ViindooStub`, DB luôn là SQLite file tạm của `HubFactory`.
- Mỗi task phải có test cho acceptance criteria của nó. `dotnet test` phải pass trước khi gửi review.
- Lệnh chuẩn (fish):
  ```fish
  dotnet build
  dotnet test
  dotnet format --verify-no-changes
  ```

## 7. DB và script SQL
- Đổi model thì:
  ```fish
  ~/.dotnet/tools/dotnet-ef migrations add <Name> -p src/SigmaHub.Web -o Data/Migrations
  ~/.dotnet/tools/dotnet-ef migrations script <PrevMigration> --idempotent -p src/SigmaHub.Web -o db/scripts/00X_<Name>.sql
  ```
  Script đầu tiên thì bỏ `<PrevMigration>`.
- Sửa tay script sau khi sinh, giống quy tắc của toast:
  1. Dòng đầu là `USE [svn_pentaho];` rồi `GO`.
  2. Đổi `[dbo].[` thành `[svn_pentaho].[dbo].[`, **trừ** `REFERENCES [dbo].[...]` (giữ 2 phần).
  3. `EXEC sp_rename N'[dbo]...` đổi thành `EXEC [svn_pentaho].[sys].[sp_rename] N'[dbo]...`. `[sys].[...]` đổi thành `[svn_pentaho].[sys].[...]`.
- Đánh số `001_`, `002_`... tăng dần, không sửa script đã giao cho user chạy (sai thì viết script mới).
- **Agent không kết nối DB và không chạy SQL.** User tự chạy trong DBeaver bằng Alt+X.
- Không có bảng nào ngoài `Hub_*`. Không đọc hay ghi bảng `SVN_*` hoặc `Toast_*`.

## 8. Viindoo
- Chỉ gọi qua `ViindooRpc`. Chỉ cho phép `search_read` (bắt buộc `limit > 0`), `read` (tối đa 500 id) và `fields_get`. Không có hàm ghi nào.
- Field mới cần đọc phải ghi vào `docs/architecture/overview.md` mục 7.
- Dev và test không gọi Viindoo thật. Kiểm chứng dữ liệu thật thì phải có user cho phép, qua PM.

## 9. Secret và appsettings (D3, D4)
- Không ghi mật khẩu hay chuỗi kết nối thật vào bất kỳ file nào được commit, kể cả docs và report.
- `appsettings.json` bị **gitignore**. Repo chỉ có `appsettings.example.json`: đủ key, giá trị secret để rỗng, có `ConnectionStrings:HubSqlite` cho dev.
  Thêm key mới thì phải thêm vào file example trong cùng commit.
- Dev chép `appsettings.example.json` thành `appsettings.json` rồi tự điền (Viindoo, super admin cho máy mình). Không dùng user-secrets.
- `appsettings.json` **được publish theo app** giống toast (D17). Trước khi publish phải kiểm tra file của máy build: `ConnectionStrings:HubSqlite` để trống, Viindoo và super admin đúng của server.
  Giá trị muốn giữ cố định trên server thì đặt ở `appsettings.Production.json` (publish không ghi đè file này). `Hub:SuperAdmins` chỉ khai ở **một** file, vì .NET gộp mảng theo chỉ số.
- Test không đọc `appsettings.json` của máy: `HubFactory` set mọi key cần qua `UseSetting`.
