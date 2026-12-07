# sigma-tools-hub — Kiến trúc tổng quan (v1.2; v1.1 đã duyệt GATE 2 ngày 2026-11-28, v1.2 thêm đa ngôn ngữ D27 — đã duyệt)

> Nguồn: CLAUDE.md mục 8, `docs/requirements/REQ-001-tools-hub.md` (v1.1), `.team/decisions.md` (D1–D15, D27), khuôn `~/work/toast-sigma`.
> Nguyên tắc: **tối thiểu**. Có 3 bảng, 1 project web, 1 project test. Không có repository layer, MediatR hay AutoMapper.
> ADR: 001 khuôn và cấu hình · 002 trang chính và phiên NV · 003 phân quyền · 004 admin · 005 điểm xác thực NV duy nhất · 006 đa ngôn ngữ vi/en.

## 1. Tech stack

| Hạng mục | Chọn | Ghi chú |
|---|---|---|
| Runtime | ASP.NET Core 8 MVC (`net8.0`) | Giống toast. Deploy IIS trên Windows |
| Đa ngôn ngữ | `RequestLocalization` (vi mặc định, en), chỉ cookie; resx dùng chung `IStringLocalizer<SharedResource>` | ADR-006 (D27). Không thêm package |
| Giao diện | Vuexy (Bootstrap 5), icon Tabler (`ti tabler-*`), Select2 và SweetAlert2 có sẵn trong Vuexy | Chép nguyên `wwwroot/themes/vuexy` từ toast |
| JS | Vanilla JS dạng IIFE, mỗi màn 1 file | Không bundler, không npm |
| DB | EF Core 8 + SQL Server `svn_pentaho.dbo`, tiền tố `Hub_` (D13) | Dev dùng SQLite `hub-dev.db`, test dùng SQLite file tạm |
| Migration | Sinh cho SQL Server (`DesignTimeDbContextFactory`), xuất `.sql` idempotent vào `db/scripts/` | App không bao giờ tự migrate DB thật |
| Viindoo | `ViindooRpc` rút gọn từ toast, **chỉ đọc** | |
| Auth | Cookie scheme `HubEmployee` (NV) và `HubAdmin` (admin) | ADR-002, 004, 005 |
| Băm mật khẩu | `PasswordHasher<T>` (PBKDF2, có sẵn trong shared framework) | |
| Chống dò | `LoginThrottle` tự viết, khoảng 30 dòng, dùng `IMemoryCache` | Không dùng thêm package |
| Test | xUnit + `WebApplicationFactory` + `ViindooStub` | |

NuGet (web): chỉ có `Microsoft.EntityFrameworkCore.SqlServer`, `.Sqlite`, `.Design` (8.0.x).

## 2. Cấu trúc thư mục

```
sigma-tools-hub/
  SigmaHub.sln
  src/SigmaHub.Web/
    Program.cs                  DI, 2 cookie scheme, EF switch SQLite/SQL Server, Data Protection, view location
    _ViewImports.cshtml, _ViewStart.cshtml
    appsettings.example.json    commit, không có secret (D4)
    appsettings.json            gitignore. Dev tự chép từ file example. Được publish theo app (D17, ADR-001)
    Data/
      HubDbContext.cs, DesignTimeDbContextFactory.cs, DevSqlite.cs (rút gọn), HubClock.cs, LoginThrottle.cs
      Migrations/
    Features/
      Portal/                   trang chính
        PortalController.cs     GET /, POST /enter, POST /leave, POST /touch
        Index.cshtml
        EmployeeAuth.cs         ĐIỂM XÁC THỰC NV DUY NHẤT (ADR-005)
        ToolVisibility.cs       tính tool được xem (hàm thuần)
      Tools/                    admin: CRUD tool và phân quyền
        ToolsController.cs, Index.cshtml, Tool.cs, ToolAccess.cs, ToolRequests.cs, ToolPalette.cs (icon + màu cố định)
      Admins/                   admin: danh sách admin
        AdminsController.cs, Index.cshtml, HubAdmin.cs
      Culture/                  CultureController: POST /culture (đổi ngôn ngữ, ADR-006)
      Account/                  đăng nhập admin, đổi mật khẩu
        AccountController.cs, Login.cshtml, ChangePassword.cshtml, AdminAuth.cs, SuperAdminOptions.cs
      Viindoo/
        ViindooRpc.cs, EmployeeDirectory.cs, DepartmentDirectory.cs, ViindooController.cs (API tra cứu cho admin)
    Shared/
      Resources/                SharedResource.resx (vi), SharedResource.en.resx, marker class SharedResource (ADR-006)
      _Layout.cshtml            layout admin (sidebar, menuItems)
      _PortalLayout.cshtml      layout trang chính (không sidebar)
      _VuexyHead.cshtml, _VuexyScripts.cshtml
    wwwroot/
      themes/vuexy/, css/site.css (có class màu .hub-color-*)
      js/shared/api.js, js/portal/portal.js, js/tools/tools.js, js/admins/admins.js
  tests/SigmaHub.Tests/         HubFactory.cs, ViindooStub.cs, *Tests.cs
  db/scripts/                   001_Init.sql, ...
```

## 3. Route

| Route | Ai vào | Mô tả |
|---|---|---|
| `GET /` | mọi người | Trang chính. Form nhập mã ở đầu trang, bên dưới là lưới tool (D2) |
| `POST /enter` | mọi người, có antiforgery và throttle | Nhập mã. Kết quả đúng hay sai đều quay về `/` (PRG), thông báo qua TempData |
| `POST /leave` | mọi người | Đổi người, tức xoá cookie NV |
| `POST /culture` | mọi người, có antiforgery | Đổi ngôn ngữ (`culture` = `vi`\|`en`, `returnUrl`). Ghi cookie rồi redirect chỉ tới URL nội bộ, ngược lại về `~/` (ADR-006) |
| `POST /touch` | NV | Giữ phiên khi người dùng đang thao tác ở trình duyệt (ADR-002) |
| `GET /admin` | admin | Chuyển tới `/admin/tools` |
| `GET/POST /admin/account/login`, `POST /admin/account/logout` | | Đăng nhập admin, có throttle |
| `GET/POST /admin/account/password` | admin DB | Đổi mật khẩu của mình |
| `GET /admin/tools`, `GET/POST /admin/tools/api[/{id}[/delete]]` | admin | CRUD tool (JSON) |
| `GET/POST /admin/tools/api/{id}/access` | admin | Đọc và ghi phân quyền của 1 tool |
| `GET /admin/viindoo/departments`, `GET /admin/viindoo/employees/{code}` | admin | Lấy từ cache, dùng cho màn phân quyền và màn thêm admin |
| `GET /admin/accounts`, `GET/POST /admin/accounts/api[...]` | admin | Quản lý admin |

- Attribute route. Mọi POST có `[ValidateAntiForgeryToken]`. API JSON trả `{ success, data | error, message }` như toast.
- Link sinh bằng `~/`, `asp-*`, `Url.Content`. JS đọc base từ `data-base` để không phụ thuộc site gốc hay sub-path.

## 4. Data model (3 bảng)

> Chuỗi giao diện nằm ở resx, không nằm trong DB. Chỉ dữ liệu tool (tên, nhóm) có thêm bản tiếng Anh (ADR-006).

### `Hub_Tool`
| Cột | Kiểu | Ràng buộc |
|---|---|---|
| Id | int identity | PK |
| Name | nvarchar(100) | bắt buộc (không unique; REQ không yêu cầu) |
| Url | nvarchar(500) | bắt buộc, `http(s)://` tuyệt đối (`Uri.TryCreate` + scheme) |
| Icon | nvarchar(50) | phải thuộc danh sách `ToolPalette.Icons` (khoảng 100 icon Tabler chọn sẵn), mặc định `tabler-apps` |
| Color | nvarchar(20) | khoá màu trong `ToolPalette.Colors` (khoảng 12 màu kiểu Odoo, D7), ví dụ `blue` |
| GroupName | nvarchar(100) null | text tự do, trim. Rỗng thì là null, hiển thị "Khác"/"Other" (D8). Là **khoá gom nhóm** |
| NameEn | nvarchar(100) null | tên tiếng Anh (D27, tuỳ chọn). Trống thì dùng `Name` |
| GroupNameEn | nvarchar(100) null | tên nhóm tiếng Anh (D27, tuỳ chọn), chỉ để hiển thị ở en. Có giá trị thì `GroupName` phải có |
| SortOrder | int | mặc định 0 |
| IsActive | bit | mặc định 1 |
| IsPublic | bit | mặc định 0 |
| CreatedAt, UpdatedAt | datetime2 | giờ VN (`HubClock`) |
| UpdatedBy | nvarchar(20) null | mã admin sửa gần nhất |

### `Hub_ToolAccess`
| Cột | Kiểu | Ràng buộc |
|---|---|---|
| Id | int identity | PK |
| ToolId | int | FK → Hub_Tool, cascade delete |
| Kind | nvarchar(20) | `department` \| `employee` |
| Value | nvarchar(20) | id `hr.department` (chuỗi) hoặc mã `SVN####` |
| Label | nvarchar(200) | tên lúc gán, dùng khi Viindoo không còn bản ghi đó |
| CreatedAt, CreatedBy | | |

Unique `(ToolId, Kind, Value)`, index `(Kind, Value)`.

### `Hub_Admin`
| Cột | Kiểu | Ràng buộc |
|---|---|---|
| Id | int identity | PK |
| EmployeeCode | nvarchar(7) | unique |
| Name | nvarchar(200) | tên lúc thêm |
| PasswordHash | nvarchar(200) | |
| PasswordChangedAt | datetime2 | dùng làm "stamp". Đổi mật khẩu thì các phiên cũ mất hiệu lực |
| CreatedAt, CreatedBy | | |

Super admin không nằm trong bảng (D3). Không có bảng NV, phòng ban hay log (D9).

## 5. Trang chính và phiên NV (ADR-002, ADR-005)

```
GET /
  current = EmployeeAuth.GetCurrentAsync(User)
     - không có cookie                     → Anonymous
     - có cookie, Viindoo đọc được, mã OK  → Employee(code, name, deptId)
     - có cookie, mã không còn active      → SignOut, Anonymous, báo "Mã không còn hiệu lực"
     - có cookie, Viindoo lỗi              → Anonymous, giữ cookie, cảnh báo "Không kiểm tra được mã, thử lại sau" (D2)
  tools = ToolVisibility.Query(db, current)         Anonymous thì chỉ có tool công khai
  render: [ô SVN|____ Xác nhận] hoặc [Xin chào <tên> (SVN0902) · nút Đổi người nổi bật]
          ô tìm kiếm · lưới chia theo GroupName (null = "Khác"/"Other", nhóm sắp theo tên hiển thị, "Khác" ở cuối), trong nhóm sắp theo SortOrder rồi tên hiển thị
          (ngôn ngữ en: tên/nhóm dùng NameEn/GroupNameEn nếu có, không thì tiếng Việt; số nhóm không đổi giữa hai ngôn ngữ, ADR-006)

POST /enter { digits }
  client: pattern \d{4}, sai thì báo ngay, không submit (AC-4)
  server: EmployeeAuth.SignInAsync(HttpContext, new EmployeeCredentials(code))
     → Ok | InvalidFormat | NotFound "Nhân viên không tồn tại." | ViindooUnavailable | Throttled
  redirect / (PRG), thông báo qua TempData. Lỗi mã hiện dưới ô mã, viền đỏ (AC-3)

Phiên (D1):
  cookie HubEmployee: claim code + claim signin_at. ExpireTimeSpan = 10 phút, SlidingExpiration, IsPersistent
  OnValidatePrincipal: now - signin_at > 12 giờ → RejectPrincipal + SignOut
  portal.js: đếm 10 phút không có pointerdown/keydown/touchstart/scroll/mousemove (throttle 1 giây) → POST /leave rồi reload, hiện "Đã tự thoát do không thao tác" (AC-13)
             có thao tác → POST /touch, throttle đầu + cuối 1 phút (lần touch cuối luôn sau thao tác cuối, ADR-002), để cookie trượt tiếp vì tìm kiếm chỉ chạy ở client
             visibilitychange/focus: tính lại thời gian rảnh theo đồng hồ, không tin vào timer bị trình duyệt treo khi tab ẩn
             nhiều tab: mốc thao tác cuối dùng chung qua localStorage + sự kiện storage (ADR-002, PM-2)

Tìm kiếm: lọc ở client trên lưới đã render, khớp cả tên tiếng Việt lẫn tiếng Anh (`data-name`, `data-name-alt`). So sánh sau khi bỏ dấu (NFD, bỏ dấu, đ→d) và đổi chữ thường. Không khớp thì hiện "Không tìm thấy tool" (AC-8, AC-9).
Mở tool: <a target="_blank" rel="noopener noreferrer"> (D6).
```

## 6. Phân quyền (ADR-003)

```
Anonymous : IsActive && IsPublic
Employee  : IsActive && (IsPublic
                         || Access.Any(Kind=department && Value=deptId)
                         || Access.Any(Kind=employee   && Value=code))
```
- Là 1 query EF với `Any`, nên mỗi tool xuất hiện đúng một lần (AC-30). Phòng ban so đúng id, không kế thừa (D10).
- Màn admin tool có những phần sau:
  - Công tắc Công khai.
  - Select2 chọn nhiều phòng ban.
  - Ô thêm mã NV. Mã phải đang active trên Viindoo, sai thì báo lỗi và không lưu (AC-32).
  - Lưu bằng cách thay toàn bộ access của tool trong 1 transaction.
- Cảnh báo ở danh sách tool:
  - "Chưa gán cho ai": tool không công khai và không có access (AC-31).
  - "N quyền không còn trên Viindoo" (D11).
  - Ghi chú cố định: "Phân quyền chỉ quyết định hiển thị link, không bảo vệ trang đích" (D14).
- **Đánh dấu "không còn trên Viindoo" (D11):** đối chiếu access `employee` với `EmployeeDirectory` và access `department` với `DepartmentDirectory`. Không xoá tự động.
  Màn admin cũng đánh dấu admin DB có mã không còn active. Viindoo lỗi thì hiện "Không kiểm tra được Viindoo" thay vì đánh dấu sai.

## 7. Admin (ADR-004)
- Đăng nhập bằng mã NV + mật khẩu.
  - Super admin: so với `Hub:SuperAdmins` trong config bằng so sánh thời gian hằng.
  - Admin DB: so với `PasswordHasher`.
  - Sai thì báo chung "Sai mã hoặc mật khẩu" (AC-18). Mã vừa là super admin vừa có trong DB thì chỉ dùng mật khẩu config và danh sách hiện 1 dòng (AC-39).
- Khoá tạm: 5 lần sai theo (IP, mã) thì khoá 5 phút (AC-19, `LoginThrottle`).
- Admin DB đăng nhập được khi mã còn active trên Viindoo (REQ G5). Nếu Viindoo lỗi thì vẫn cho đăng nhập vì đã có mật khẩu. Super admin không cần kiểm Viindoo.
- Cookie `HubAdmin` 8 giờ sliding. `OnValidatePrincipal` kiểm admin còn tồn tại và stamp mật khẩu khớp, nên bị xoá hoặc đổi mật khẩu là các phiên cũ bị đăng xuất (AC-34).
- Quản lý admin (D12): mọi admin được thêm và xoá admin DB.
  - Không xoá được chính mình. Super admin chỉ hiện để xem.
  - Thêm admin: mã phải active trên Viindoo, không trùng, không trùng super admin, mật khẩu ≥ 8 ký tự.
  - Có nút đặt lại mật khẩu. Admin DB tự đổi được mật khẩu (phải nhập mật khẩu cũ, AC-37). Super admin không đổi mật khẩu trên giao diện (AC-38).

## 8. Viindoo (chỉ đọc, D15)
`ViindooRpc` lấy từ toast, chỉ giữ login, `PostAsync`, `SearchReadAsync` (bắt buộc limit), `ReadAsync`, `Str`. Whitelist chỉ có `search_read`, `read`, `fields_get`. Không có hàm ghi.

| Dữ liệu | Model / field | Quy tắc |
|---|---|---|
| Mã NV | `hr.employee.category` (`id`, `name`), limit 5000 (thực tế khoảng 230, T-003) | Bỏ khoảng trắng, viết hoa, phải là `SVN` + 4 số. Thẻ sai dạng thì bỏ |
| NV | `hr.employee` (`id`, `name`, `category_ids`, `department_id`, `__last_update`), limit 5000 (thực tế 162 active, T-003) | `search_read` mặc định chỉ trả bản ghi `active`, nên NV đã lưu trữ không hợp lệ (D11). Mã trùng thì lấy `__last_update` mới nhất, bằng nhau thì lấy id nhỏ nhất (AC-12, giống toast) |
| Phòng ban | `hr.department` (`id`, `complete_name`), limit 1000 (thực tế 36, T-003) | Dùng cho Select2 và đánh dấu D11 |

- `EmployeeDirectory` và `DepartmentDirectory` là singleton, cache bằng `IMemoryCache` 1 giờ.
  - Lỗi thì đánh dấu **unavailable** trong 1 phút. Khác toast: toast trả danh sách rỗng và cho qua; hub phải phân biệt "không có" với "không đọc được" (D2).
  - Trả kết quả kiểu `DirectoryResult { Available, Items }`.
- Mỗi giờ đọc 2 lần, chạy khi có request đầu tiên. Dữ liệu thật (T-003, 28/11/2026) chỉ khoảng 160 NV active và 230 thẻ, nên tải không đáng kể và limit 5000 thừa đủ.
- Đã kiểm chứng (T-003): khoảng 11% NV active không có phòng ban, và khoảng 17% NV active không có thẻ dạng `SVN####` (những NV này không nhập mã được, cần HR gắn thẻ). Chi tiết ở `.team/reports/T-003-techlead.md`.

## 9. Cấu hình (chỉ tên key, D3/D4)
`appsettings.json` bị gitignore. Repo chỉ commit `appsettings.example.json`, có đủ key nhưng giá trị secret để rỗng.

| Key | Mô tả |
|---|---|
| `ConnectionStrings:Hub` | SQL Server `svn_pentaho`, cùng dạng với `ConnectionStrings:Toast` |
| `ConnectionStrings:HubSqlite` | Có key này thì dùng SQLite (dev). Server phải để trống hoặc xoá key |
| `Viindoo:Url`, `:Db`, `:Login`, `:Password` | Cùng cấu trúc với toast |
| `Hub:SuperAdmins[i]:EmployeeCode`, `:Password` | D3. Mật khẩu rỗng thì không đăng nhập được. Đọc bằng `IOptionsMonitor` nên sửa file không cần restart |
| `Hub:TimeZone` | Mặc định `Asia/Ho_Chi_Minh` |
| `Hub:DataProtectionKeysDir` | Mặc định Windows: `C:\ProgramData\SigmaHub\DataProtection-Keys` (DPAPI) |

Thời gian phiên (10 phút / 12 giờ / 8 giờ) và ngưỡng khoá để là hằng số trong code. Chỉ đưa ra config khi user cần đổi.

## 10. Bảo mật
- `POST /culture`: whitelist `vi`/`en`, antiforgery, redirect chỉ qua `Url.IsLocalUrl` (chống open redirect). Ngôn ngữ mặc định luôn là vi, không theo `Accept-Language` (ADR-006).
- Antiforgery cho mọi POST. Data Protection key cố định (như toast).
- Throttle `/enter` và login admin (ADR-002, 004). Không log mật khẩu.
- Validate tool: URL chỉ cho `http`/`https`, icon và màu phải thuộc danh sách cố định. Razor encode mặc định, không dùng `Html.Raw` với dữ liệu người dùng.
- Hub chỉ ẩn hoặc hiện link (D14). Mã NV không phải bí mật. Màn admin có ghi chú điều này.

## 11. Chiến lược test
- `HubFactory`: SQLite file tạm, key Data Protection ở thư mục tạm, `Hub:SuperAdmins` qua `UseSetting`, `ConnectionStrings:HubSqlite` trỏ file tạm. Không đọc `appsettings.json` của máy (dùng `UseSetting` cho mọi key cần).
- `ViindooStub`: assert mọi `search_read` có `limit > 0` và không có hàm ghi nào được gọi. Có chế độ "lỗi" để test D2.
- Unit test:
  - `ToolVisibility` với mọi tổ hợp, trùng quyền chỉ ra 1 lần.
  - `EmployeeAuth`: định dạng, không tìm thấy, Viindoo lỗi, hết 12 giờ.
  - `EmployeeDirectory`: thẻ sai dạng, có khoảng trắng, mã trùng, phòng ban null, trạng thái unavailable.
  - `LoginThrottle`, validate `ToolRequest`, so khớp tìm kiếm bỏ dấu (nếu đặt ở server thì test C#, ở JS thì QA kiểm).
- Integration: `/` khi anonymous chỉ ra tool công khai, `/enter` với mọi kết quả, đổi người, admin login (super, DB, sai, khoá, admin bị xoá, đổi mật khẩu thì phiên cũ bị đá), CRUD tool, phân quyền và hiệu lực ở portal, đánh dấu D11, quản lý admin. `/admin/*` chưa login thì redirect, XHR thì 401.
- Đa ngôn ngữ (ADR-006): `POST /culture` (whitelist, open redirect, antiforgery), mặc định vi dù có `Accept-Language: en`, resx vi/en đủ key và khớp placeholder, key `Js.*` ra `HubI18n`, fallback `NameEn`/`GroupNameEn`, gom nhóm không tách theo ngôn ngữ, validate `NameEn`/`GroupNameEn`.
- Smoke: layout render, CSS Vuexy được serve, link không còn `~/`.
- Timer rảnh 10 phút ở client: QA kiểm thủ công hoặc e2e. Phần server (sliding 10 phút, trần 12 giờ) có test integration với clock giả lập (`HubClock` cho phép test đặt giờ).
