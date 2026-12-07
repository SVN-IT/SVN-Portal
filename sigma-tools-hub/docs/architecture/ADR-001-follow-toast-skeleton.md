# ADR-001: Dựng theo khuôn toast-sigma, tối thiểu; appsettings.json gitignore và publish theo app

- Trạng thái: Đã duyệt (GATE 2, 2026-11-28). Sửa theo D17 (28/11/2026)
- Ngày: 28/11/2026 (v1.1 theo D3, D4, D13; v1.2 theo D17)

## Context
User đã chốt stack theo `~/work/toast-sigma`. Bản Toast cũ bị bỏ vì over-engineer (16 bảng, 5 project). Phạm vi của hub nhỏ.
D13 chốt tên `SigmaHub` và tiền tố `Hub_`. D4: `appsettings.json` gitignore giống toast, commit `appsettings.example.json`.
D3: super admin khai trong `appsettings.json`.
D17: user chọn **publish `appsettings.json` theo app giống toast**, đảo lại đề xuất "không publish" của bản v1.1.

## Decision
- 1 project `src/SigmaHub.Web` và 1 project `tests/SigmaHub.Tests`. Namespace `SigmaHub.Web.Features.<X>`. Có 5 feature: Portal, Tools, Admins, Account, Viindoo.
- Lấy từ toast: view location theo feature, Data Protection key cố định, cookie auth trả 401 cho XHR, `DesignTimeDbContextFactory`,
  quy tắc sửa script SQL, `ViindooStub` và `WebApplicationFactory`, `HubClock`.
- Không lấy: `DevSqlite` bản đầy đủ (hub chỉ cần backup rồi tạo lại), ClientLog, AppVersion, Settings, hàm ghi Viindoo.
- Bảng `Hub_*`, migration history ở `Hub__EFMigrationsHistory`. Chỉ có 3 bảng.
- `appsettings.json` bị gitignore. Commit `appsettings.example.json` (đủ key, secret rỗng).
- **`appsettings.json` được publish theo app** (mặc định của SDK Web, csproj không cần cấu hình gì thêm), giống toast.
  Vì vậy file `appsettings.json` trên máy build chính là file sẽ chạy trên server.
- App vẫn đọc `appsettings.Production.json` theo mặc định của ASP.NET Core. Server có thể dùng file này để ghi đè, ví dụ chuỗi kết nối thật, như toast đang làm.

## Alternatives
- Clean architecture nhiều project: bị loại (over-engineer).
- Không publish `appsettings.json`, server tự giữ file riêng (đề xuất ở v1.1): user không chọn (D17), để quy trình deploy giống toast.
- Super admin chỉ để trong `appsettings.Production.json` trên server: vẫn chạy được nhờ cấu hình .NET gộp, nhưng không phải cách mặc định theo D3.

## Consequences
- **Người build bản publish chịu trách nhiệm nội dung `appsettings.json` của máy mình**: đúng Viindoo, đúng super admin của server, và `ConnectionStrings:HubSqlite` phải để trống.
  Nếu không, server sẽ chạy SQLite. T-110 (README) phải có checklist trước khi publish.
- Mỗi lần deploy đều ghi đè `appsettings.json` trên server. Sửa trực tiếp trên server (ví dụ đổi mật khẩu super admin) mà không sửa ở máy build thì lần deploy sau sẽ mất.
  Chỗ nào muốn giữ cố định trên server thì đặt ở `appsettings.Production.json` (publish không đụng tới file này).
- Cấu hình .NET gộp mảng **theo chỉ số**. Nếu `Hub:SuperAdmins` có ở cả hai file thì phần tử `[i]` của `appsettings.Production.json` ghi đè phần tử `[i]` của `appsettings.json`,
  còn các phần tử dư của `appsettings.json` vẫn còn hiệu lực. README phải ghi: chỉ khai `Hub:SuperAdmins` ở **một** file.
- Thiếu key Viindoo thì app vẫn chạy: tool công khai vẫn xem được, nhập mã thì báo "Không kiểm tra được mã".
