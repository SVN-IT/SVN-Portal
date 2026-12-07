# T-002 — techlead — DONE (vòng 2; dòng T-101/T-110 sửa theo D17 ở T-003)

## Đã làm
- Đọc `docs/requirements/REQ-001-tools-hub.md` (lúc đọc đã là **v1.1**) và `.team/decisions.md` (D1–D15).
  Toast-sigma đã đọc ở vòng 1. Vòng này chỉ đọc thêm danh sách icon và lib trong Vuexy (có 5892 class `tabler-*`, có Select2 và SweetAlert2).
- Cập nhật tài liệu kiến trúc theo các quyết định và bỏ toàn bộ đánh dấu `[chờ REQ]`/`[chờ user]`. Số AC trong docs đã khớp với REQ v1.1.
- Các điểm chính đã áp dụng:
  - **D2:** `/` là trang duy nhất (không redirect, bỏ trang `/enter` riêng). Anonymous thấy tool công khai. Form mã nằm trên cùng. `/enter` và `/leave` dùng PRG.
    Viindoo lỗi: coi như chưa nhận diện, giữ cookie, hiện cảnh báo.
  - **D1:** cookie `HubEmployee` sliding 10 phút (persistent), claim `signin_at`, `OnValidatePrincipal` đặt trần cứng 12 giờ.
    `portal.js` tính thời gian rảnh theo mốc `Date.now()`: rảnh 10 phút thì `POST /leave` rồi reload. Có thao tác thì `POST /touch` tối đa 2 phút một lần để cookie trượt tiếp (ADR-002).
  - **D3/D4:** super admin (mã + mật khẩu) đọc từ `appsettings.json`. `appsettings.json` bị gitignore, commit `appsettings.example.json`.
    **Đề xuất thêm:** `appsettings.json` không được publish (`CopyToPublishDirectory=Never`), lý do ở ADR-001. **Đã bị đảo bởi D17: publish như toast.**
  - **D5:** ADR-005 mới. Một class `EmployeeAuth` là điểm nhận diện NV duy nhất, không có interface. Ghi rõ 3 điểm phải sửa khi thêm mật khẩu NV: 1 bảng, `EmployeeAuth`, form.
  - **D11:** `AccessCheck.Mark` đối chiếu access và admin DB với cache Viindoo, trả `orphan: true|false|null`. UI hiện nhãn "Không còn trên Viindoo". Không xoá tự động.
  - **D6, D7, D8, D10, D12, D13, D14, D15:** đã đưa vào overview và các ADR. Icon và màu chọn từ danh sách cố định `ToolPalette`.
  - Bỏ ràng buộc unique tên tool vì REQ v1.1 không yêu cầu.
  - Admin DB có mã không còn active thì không đăng nhập được khi Viindoo đọc được (theo REQ G5). Super admin không bị kiểm Viindoo.
  - Throttle gom về 1 class `LoginThrottle`:
    - admin: theo (IP, mã), 5 lần sai thì khoá 5 phút.
    - `/enter`: theo IP, 20 lần mã không tồn tại trong 5 phút thì khoá 2 phút.
    - Không dùng built-in `RateLimiter`.

## File thay đổi
- `docs/architecture/overview.md` (viết lại thành v1.1)
- `docs/architecture/conventions.md` (git ignore, mục secret/appsettings, timer JS)
- `docs/architecture/ADR-001-follow-toast-skeleton.md` (viết lại: appsettings gitignore và không publish)
- `docs/architecture/ADR-002-employee-code-entry.md` (viết lại: trang 1 màn hình, phiên 10 phút / 12 giờ, throttle)
- `docs/architecture/ADR-003-permission-model.md` (viết lại: D10, đánh dấu D11, D14)
- `docs/architecture/ADR-004-admin-auth.md` (viết lại: super admin trong config, stamp, G5, AC-39)
- `docs/architecture/ADR-005-single-employee-auth-point.md` (mới)
- `.team/reports/T-002-techlead.md` (ghi đè)

## Danh sách task triển khai (nháp v2, PM duyệt và đánh lại số)
Mọi task: có unit/integration test, pass `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`. AC đánh số theo REQ-001 v1.1.

| ID | Tiêu đề | Phụ thuộc | Acceptance criteria chính |
|---|---|---|---|
| T-101 | Skeleton: sln, `SigmaHub.Web`, `SigmaHub.Tests`, Program.cs, Vuexy, `_Layout` + `_PortalLayout`, `HubClock`, DevSqlite rút gọn, `appsettings.example.json` | GATE 2 | Build và test pass. `/` render layout portal, `/admin/account/login` render layout không menu, CSS Vuexy được serve (smoke). Không có `Controllers/`, `Views/`. `.gitignore` có `publish/`, `*.zip`, `appsettings.json`. `appsettings.json` **được publish** theo mặc định (D17, không thêm `CopyToPublishDirectory=Never`). Data Protection như toast |
| T-102 | Data model 3 bảng + migration `Init` + `db/scripts/001_Init.sql` | T-101 | Đúng overview mục 4. Script có `USE [svn_pentaho]`, tên 3 phần, idempotent. SQLite dev tự tạo bảng |
| T-103 | Viindoo read-only: `ViindooRpc` rút gọn, `EmployeeDirectory` (+department, `Available`), `DepartmentDirectory`, `ViindooStub` (có chế độ lỗi) | T-101 | Chỉ cho `search_read`/`read`/`fields_get`. Thiếu limit thì throw. Test: thẻ sai dạng hoặc có khoảng trắng, mã trùng (mới nhất, bằng nhau lấy id nhỏ nhất, AC-12), phòng ban null, Viindoo lỗi thì `Available=false` và app không vỡ |
| T-104 | `LoginThrottle` + `EmployeeAuth` + `PortalController` (`/enter`, `/leave`, `/touch`) + cookie 10 phút / 12 giờ | T-102, T-103 | AC-3, AC-4 (server cũng kiểm), AC-5, AC-11, AC-14, AC-15 phần server. NV nghỉ việc thì cookie bị xoá. Throttle hoạt động. Chỉ `EmployeeAuth` chạm cookie NV (ADR-005) |
| T-105 | Trang chính: lưới tool theo quyền, chia nhóm, tìm kiếm bỏ dấu, mở tab mới, timer tự thoát 10 phút | T-104 | AC-1, AC-2, AC-6–AC-10, AC-13. `ToolVisibility` có unit test đủ tổ hợp, trùng quyền ra 1 lần (AC-30). Timer theo mốc thời gian |
| T-106 | Admin login: `AdminAuth` (super admin config + DB hash), logout, đổi mật khẩu, khoá tạm, `OnValidatePrincipal` (tồn tại + stamp) | T-102, T-103 | AC-16–AC-19, AC-34 (phiên bị vô hiệu), AC-37, AC-38, AC-39, G5 |
| T-107 | Admin: CRUD tool + `ToolPalette` (icon Tabler, màu cố định) | T-106 | AC-20–AC-26. URL chỉ http/https. Icon và màu phải thuộc danh sách. `UpdatedBy` được ghi. Xoá có xác nhận SweetAlert2 và cascade |
| T-108 | Admin: phân quyền tool + đánh dấu D11 + cảnh báo "chưa gán cho ai" + ghi chú D14 | T-103, T-107 | AC-27–AC-32. `AccessCheck.Mark` có unit test (true/false/null). Lưu thay toàn bộ access trong 1 transaction. Integration: gán xong thì portal thấy tool |
| T-109 | Admin: quản lý admin | T-106 | AC-33–AC-36, AC-39 (1 dòng). Đánh dấu admin DB không còn trên Viindoo |
| T-110 | README: chạy dev (fish), tạo `appsettings.json` từ file example, sinh script SQL, các bước deploy lần đầu, checklist `appsettings.json` trước khi publish (D17) | T-101..T-109 | README đủ các bước, chỉ ghi tên key |

Thứ tự: T-101 → (T-102 ∥ T-103) → T-104 → (T-105 ∥ T-106) → T-107 → (T-108 ∥ T-109) → T-110.
So với vòng 1: T-104 nay gồm cả throttle và `EmployeeAuth`; T-105 thêm timer; T-106 thêm stamp, G5, AC-39; T-108 thêm D11 và D14.

## Kết quả kiểm tra
- Không có code nên không chạy build hay test.
- Đã chạy `grep '\[chờ\|chờ REQ\|chờ user'` trên `docs/architecture/*.md`: không còn đánh dấu nào. Chỉ còn tiêu đề "chờ GATE 2", là trạng thái đúng của tài liệu.
- Không đọc thêm secret nào. Không có giá trị secret nào trong docs.

## Câu hỏi / rủi ro / việc còn lại
1. **(Đã chốt D17: publish như toast)** **Cần PM/user xác nhận:** `appsettings.json` không publish theo app (ADR-001). Hệ quả: lần deploy đầu phải tạo file trên server từ `appsettings.example.json`.
   Nếu user muốn publish như toast thì phải chấp nhận việc mỗi lần deploy, super admin và secret của máy dev ghi đè lên server.
2. **Ngưỡng throttle** (REQ G6 chưa chốt). Tôi đặt hằng số: admin 5 lần sai theo (IP, mã) thì khoá 5 phút; `/enter` 20 lần mã không tồn tại theo IP trong 5 phút thì khoá 2 phút.
   Rủi ro: cả xưởng có thể ra ngoài chung 1 IP. Cần user duyệt cùng GATE 2.
3. **Câu hỏi #14 của REQ** ("xem thử với tư cách mã X") chưa có trong D1–D15 nên **không** đưa vào v1. Nếu user muốn thì thêm 1 task nhỏ sau T-108.
4. **Rủi ro dữ liệu Viindoo** (giữ từ vòng 1): chưa kiểm chứng tỉ lệ NV có `department_id`, và số thẻ và NV có dưới 5000 không. Cần user cho phép đọc thử (query có limit).
5. Mật khẩu super admin dạng chữ thường trong `appsettings.json` trên server (theo D3). Cần giới hạn quyền đọc file đó.
6. REQ đang lên v1.1 song song. Tôi đã đọc bản v1.1 hiện có; nếu BA đổi số AC hoặc nội dung thì cần đối chiếu lại bảng task.

STATUS: DONE T-002
