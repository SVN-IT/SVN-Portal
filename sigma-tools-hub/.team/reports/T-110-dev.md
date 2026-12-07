# T-110 — dev — DONE

## Đã làm
- Branch `feat/T-110-readme` tách từ `feat/T-109-admin-mgmt` (HEAD `067556e`).
- Viết `README.md` ở gốc repo (tiếng Việt), gồm:
  - Giới thiệu sản phẩm, tech stack, cấu trúc thư mục.
  - Yêu cầu: .NET 8, `dotnet-ef` 8.0.11, `pwsh` + `node` cho e2e.
  - Chạy dev (fish): `cp` file example → `appsettings.json`, bảng key cần điền ở máy dev (`HubSqlite`, `Hub:DevSeed`,
    `Hub:SuperAdmins`, Viindoo để trống vẫn chạy được), `dotnet watch --launch-profile http` (cổng 5138), cơ chế tạo lại
    `hub-dev.db` khi model đổi, key dev trong `keys/`.
  - Chạy test: `dotnet build/test/format --verify-no-changes`; e2e Playwright: cài Chromium (`playwright.ps1 install chromium`,
    `brew install --cask powershell`), `dotnet test tests/SigmaHub.E2E`, skip khi thiếu browser, `E2E_REQUIRE_BROWSER=1`.
    Nội dung khớp `tests/SigmaHub.E2E/README.md` trên branch `test/T-112-playwright`.
  - Sinh script SQL: lệnh `dotnet-ef migrations add/script --idempotent` + 3 bước sửa tay (theo conventions §7).
  - Deploy IIS: chuẩn bị server (Hosting Bundle, No Managed Code); chạy `001_Init.sql` rồi `002_AddToolEnglishNames.sql`
    **trước** khi deploy app; checklist `appsettings.json` trước khi publish theo D17 / conventions §9 (HubSqlite trống,
    `Hub`, Viindoo, SuperAdmins chỉ khai ở một file, DevSeed false, TimeZone, DataProtectionKeysDir);
    `appsettings.Production.json` trên server; `dotnet publish`; kiểm tra nhanh sau deploy; Data Protection keys
    (thư mục mặc định, DPAPI LocalMachine, quyền ghi cho app pool identity, không xoá, chuyển server thì key mới).
  - Bảng cấu hình chỉ ghi tên key, không có giá trị thật.
- Mọi chi tiết đã đối chiếu với code: `Program.cs` (SQLite/SQL Server, Data Protection), `DevSqlite.cs`, `HubClock.Use`
  (trống → mặc định), `launchSettings.json`, route `/admin`, nội dung 2 script SQL, `appsettings.example.json`.

## File thay đổi
- `README.md` (mới) — commit `db1f26a docs: add README with dev setup, tests, SQL scripts and IIS deploy guide`.
- Chỉ `git add README.md`. Không đụng `.team/board.md` và `.team/reports/T-109-techlead.md` (đang thay đổi sẵn trong working tree, của PM/techlead).

## Kết quả kiểm tra
- `dotnet build`: 0 Error(s).
- `dotnet test`: `Passed! - Failed: 0, Passed: 364, Skipped: 0, Total: 364` (log `DbUpdateException` / `/error 500` trong output là của các test cố ý kiểm tra đường lỗi).
- `dotnet format --verify-no-changes`: exit 0.
- `grep -i "password=|server=|user id" README.md`: không có kết quả (không có secret).
- Không chạy e2e (task chỉ là docs; e2e nằm ở branch `test/T-112-playwright`).

## Câu hỏi / rủi ro / việc còn lại
- README trỏ tới `tests/SigmaHub.E2E/README.md`; file này chỉ có sau khi `test/T-112-playwright` được merge cùng cụm.
- Phần "Chuẩn bị server" (Hosting Bundle, app pool No Managed Code, quyền ghi thư mục key cho `IIS AppPool\<tên pool>`) là
  hướng dẫn chuẩn cho ASP.NET Core 8 trên IIS; tên site/pool cụ thể trên server không có trong repo nên để dạng placeholder.
- Hướng dẫn cho QA: đọc README, đối chiếu từng bước với AC dòng T-110 (`.team/reports/T-002-techlead.md`); thử làm theo mục
  "Chạy dev" trên máy sạch (worktree QA): `cp` example → `appsettings.json`, khai super admin, `Hub:DevSeed=true`, chạy app,
  đăng nhập `/admin`; chạy các lệnh test trong README. Không cần SQL Server hay Viindoo thật.
