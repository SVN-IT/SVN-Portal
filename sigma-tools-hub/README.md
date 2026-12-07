# sigma-tools-hub

Cổng tập trung các tool và trang web nội bộ của Sigma. Giao diện dạng lưới icon, giống app menu của Viindoo/Odoo.

- **Trang chính** (`/`): ai cũng thấy ngay các tool công khai. Nhân viên nhập mã `SVN` + 4 chữ số; hệ thống kiểm tra mã trên
  Viindoo (chỉ đọc) rồi hiện thêm tool theo phòng ban hoặc gán riêng cho người đó. Bấm tool thì mở ở tab mới. Có ô tìm kiếm,
  có nút "Đổi người", phiên tự thoát sau 10 phút không thao tác. Giao diện có tiếng Việt (mặc định) và tiếng Anh.
- **Trang admin** (`/admin`): thêm, sửa, xoá tool (tên, URL, icon, màu, nhóm, thứ tự, bật/tắt), phân quyền (công khai,
  phòng ban, từng mã NV) và quản lý admin. Đăng nhập bằng mã NV + mật khẩu.
- Quyền cuối cùng = công khai ∪ phòng ban ∪ cá nhân. Hub chỉ ẩn hoặc hiện link; trang đích tự lo bảo mật của nó.

Tech stack giống `toast-sigma`: ASP.NET Core 8 MVC, giao diện Vuexy, EF Core + SQL Server (`svn_pentaho.dbo`, bảng tiền tố
`Hub_`), deploy IIS. Máy dev dùng SQLite. Viindoo chỉ là nguồn dữ liệu đọc (nhân viên, thẻ mã NV, phòng ban).

## Cấu trúc

```
src/SigmaHub.Web/          app web, chia thư mục theo chức năng
  Program.cs               DI, cookie, EF (SQLite/SQL Server), Data Protection
  Features/<Tên>/          controller + view + service của từng chức năng (Portal, Tools, Admins, Account, Viindoo)
  Shared/                  layout Vuexy, partial và resource ngôn ngữ dùng chung
  Data/                    HubDbContext, migration
  appsettings.example.json file mẫu, đủ key, không chứa secret
tests/SigmaHub.Tests/      xUnit: unit + integration (nằm trong SigmaHub.sln)
tests/SigmaHub.E2E/        Playwright for .NET: test trình duyệt (không nằm trong solution)
db/scripts/                script SQL idempotent cho SQL Server, chạy tay theo thứ tự 001, 002, ...
docs/                      requirement, kiến trúc, QA
```

## Yêu cầu

- .NET SDK 8.
- `dotnet-ef` (chỉ cần khi sinh script SQL): `dotnet tool install --global dotnet-ef --version 8.0.11`.
- Chạy e2e: PowerShell (`pwsh`) để cài Chromium cho Playwright, `node` cho phần harness JS (không có thì phần đó được skip).

## Chạy dev

Shell fish, đứng ở gốc repo:

```fish
cp src/SigmaHub.Web/appsettings.example.json src/SigmaHub.Web/appsettings.json
```

`appsettings.json` đã gitignore, **không commit file này**. Mở file và điền cho máy mình:

| Key | Ở máy dev |
|---|---|
| `ConnectionStrings:HubSqlite` | Giữ `Data Source=hub-dev.db`. Có giá trị thì app dùng SQLite và tự tạo bảng khi khởi động |
| `ConnectionStrings:Hub` | Để trống |
| `Hub:DevSeed` | `true` nếu muốn có sẵn vài tool mẫu (chỉ chèn khi DB SQLite còn trống, không bao giờ chạy với SQL Server) |
| `Hub:SuperAdmins[0]:EmployeeCode`, `:Password` | Mã NV và mật khẩu tự đặt để đăng nhập `/admin` trên máy mình. Mật khẩu rỗng thì không đăng nhập được |
| `Viindoo:Url`, `:Db`, `:Login`, `:Password` | Có thể để trống. Khi đó trang chính vẫn hiện tool công khai, kèm thông báo "không kiểm tra được mã" |

Chạy app:

```fish
cd src/SigmaHub.Web
dotnet watch --launch-profile http
```

Mở http://localhost:5138 (trang chính) hoặc http://localhost:5138/admin (đăng nhập bằng super admin vừa khai).

Ghi chú:
- DB chạy thử là file `src/SigmaHub.Web/hub-dev.db`. Khi model đổi, app tự đổi tên file cũ thành `hub-dev.db.bak-<thời gian>`
  rồi tạo DB mới (giữ 5 bản sao lưu gần nhất). Xoá `hub-dev.db` và `hub-dev.db.schema` để làm lại từ đầu.
- Data Protection key ở máy dev nằm trong `src/SigmaHub.Web/keys/` (đã gitignore).
- Super admin đọc bằng `IOptionsMonitor`: sửa `appsettings.json` rồi lưu là có hiệu lực, không cần chạy lại app.

## Chạy test

Suite thường (unit + integration) không cần browser, không gọi Viindoo thật, không đụng SQL Server, không đọc
`appsettings.json` của máy:

```fish
dotnet build
dotnet test
dotnet format --verify-no-changes
```

### E2E Playwright

Project `tests/SigmaHub.E2E` **không nằm trong `SigmaHub.sln`**, nên `dotnet test` ở trên không bao giờ cần browser.
Chi tiết xem `tests/SigmaHub.E2E/README.md`.

Cài Chromium (lần đầu; chỉ tải browser về máy):

```fish
dotnet build tests/SigmaHub.E2E
pwsh tests/SigmaHub.E2E/bin/Debug/net8.0/playwright.ps1 install chromium
```

- macOS chưa có `pwsh`: `brew install --cask powershell`.
- Hoặc `dotnet tool install --global playwright` rồi `playwright install chromium` (phải cùng phiên bản Playwright của project).
- Đặt `PLAYWRIGHT_BROWSERS_PATH` nếu muốn đổi thư mục lưu browser.

Chạy e2e:

```fish
dotnet test tests/SigmaHub.E2E
```

Máy chưa cài Chromium thì test browser được **skip** (không fail). Muốn bắt buộc phải có browser (CI):

```fish
env E2E_REQUIRE_BROWSER=1 dotnet test tests/SigmaHub.E2E
```

E2E chạy app trên Kestrel `127.0.0.1` với SQLite tạm, Data Protection key tạm và Viindoo giả; không đọc file cấu hình thật,
không gọi mạng ngoài.

## Sinh script SQL

App **không bao giờ tự migrate** DB thật. Đổi model thì sinh migration (cho SQL Server) và xuất script idempotent, không cần
kết nối DB:

```fish
~/.dotnet/tools/dotnet-ef migrations add <Name> -p src/SigmaHub.Web -o Data/Migrations
~/.dotnet/tools/dotnet-ef migrations script <PrevMigration> --idempotent -p src/SigmaHub.Web -o db/scripts/00X_<Name>.sql
```

`<PrevMigration>` là migration ngay trước (xem `src/SigmaHub.Web/Data/Migrations/`). Sau khi sinh, sửa tay script:

1. Dòng đầu là `USE [svn_pentaho];` rồi `GO`.
2. Đổi `[dbo].[` thành `[svn_pentaho].[dbo].[`, **trừ** `REFERENCES [dbo].[...]` (giữ 2 phần).
3. `EXEC sp_rename N'[dbo]...` đổi thành `EXEC [svn_pentaho].[sys].[sp_rename] N'[dbo]...`; `[sys].[...]` đổi thành `[svn_pentaho].[sys].[...]`.

Đánh số `001_`, `002_`... tăng dần. Script đã giao cho người chạy thì không sửa nữa; sai thì viết script mới.
Script chỉ tạo hoặc sửa bảng `Hub_*` và bảng lịch sử `Hub__EFMigrationsHistory`.

## Deploy lên IIS

### Chuẩn bị server (một lần)

- Cài **ASP.NET Core 8 Hosting Bundle** trên server Windows.
- Tạo site (hoặc application) trong IIS trỏ tới thư mục app. Application pool đặt **No Managed Code**.
- `web.config` trong project chỉ nâng giới hạn upload của IIS (video trình chiếu); `dotnet publish` tự thêm phần còn lại.
- Trình chiếu: tạo thư mục lưu file (mặc định `C:\ProgramData\SigmaHub\Media`, xem `Signage:StoragePath`) và cấp quyền
  **Modify** cho tài khoản app pool. Thư mục này nằm ngoài thư mục site nên deploy bản mới không đụng tới file đã upload.

### 1. Chạy script SQL trước

Chạy **trước** khi deploy bản app cần đến chúng, trên database `svn_pentaho`, theo đúng thứ tự (ví dụ trong DBeaver: mở file,
Alt+X để chạy cả script):

1. `db/scripts/001_Init.sql`: tạo các bảng `Hub_*` và `Hub__EFMigrationsHistory`.
2. `db/scripts/002_AddToolEnglishNames.sql`: thêm cột tên tiếng Anh và nhóm tiếng Anh cho tool.
3. `db/scripts/003_AddSignage.sql`: thêm 4 bảng trình chiếu `Hub_Media`, `Hub_Playlist`, `Hub_PlaylistItem`, `Hub_Screen`.

Script idempotent (kiểm tra `Hub__EFMigrationsHistory`), chạy lại không sao. Các lần deploy sau chỉ cần chạy những script mới.

### 2. Checklist `appsettings.json` trước khi publish

`appsettings.json` **được publish theo app** (giống toast), nên file trên máy build sẽ ghi đè file trên server. Trước khi
publish, mở `src/SigmaHub.Web/appsettings.json` của máy build và kiểm tra:

- [ ] `ConnectionStrings:HubSqlite` **để trống** (hoặc xoá key). Còn giá trị thì app chạy bằng SQLite thay vì SQL Server.
- [ ] `ConnectionStrings:Hub` là chuỗi kết nối SQL Server `svn_pentaho` của server (cùng dạng với `ConnectionStrings:Toast`
      của toast), hoặc để trống nếu khai ở `appsettings.Production.json`.
- [ ] `Viindoo:Url`, `:Db`, `:Login`, `:Password` đúng của server (hoặc khai ở `appsettings.Production.json`).
- [ ] `Hub:SuperAdmins` đúng của server, mật khẩu không rỗng, và **chỉ khai ở một file** (`appsettings.json` hoặc
      `appsettings.Production.json`): .NET gộp mảng theo chỉ số nên khai ở cả hai sẽ trộn lẫn phần tử.
- [ ] `Hub:DevSeed` là `false`.
- [ ] `Hub:TimeZone` là `Asia/Ho_Chi_Minh` (hoặc để trống để dùng mặc định).
- [ ] `Hub:DataProtectionKeysDir` để trống (dùng mặc định) hoặc trỏ tới thư mục cố định trên server, xem mục 4.
- [ ] `Signage:StoragePath` để trống (mặc định) hoặc là **đường dẫn tuyệt đối** ngoài thư mục site.
- [ ] `Signage:AllowedNetworks` gồm các dải mạng LAN có TV (để trống = các dải mạng nội bộ 10.x, 172.16-31.x, 192.168.x).
- [ ] `Signage:MaxFileMb` không quá 2048 (giới hạn upload của IIS trong `web.config`).

Giá trị muốn giữ cố định trên server (chuỗi kết nối, mật khẩu Viindoo, super admin) nên đặt ở `appsettings.Production.json`
cạnh `SigmaHub.Web.dll` trên server. File này không có trong repo nên publish không ghi đè. App pool chạy với môi trường
mặc định `Production` nên file này được nạp sau `appsettings.json` và đè lên các key trùng.

Không chép chuỗi kết nối hay mật khẩu thật vào repo, docs hay report.

### 3. Publish và chép lên server

```fish
./publish.sh              # build, unit + e2e tests, publish, check appsettings, zip
./publish.sh --skip-e2e   # skip the Playwright e2e suite
```

Script chỉ tạo file zip (`sigma-tools-hub-<ngày-giờ>-<commit>.zip` ở gốc repo) khi mọi bước đều pass. Trong bản publish,
script tự xoá `ConnectionStrings:HubSqlite` và kiểm tra checklist ở mục 2, không in giá trị bí mật nào ra.
Lệnh publish tay vẫn dùng được: `dotnet publish src/SigmaHub.Web -c Release -o publish`.

Thư mục `publish/` và file zip đã gitignore. Chép nội dung `publish/` vào thư mục site trên server
(dừng site hoặc app pool trước khi chép đè để tránh khoá file, chép xong thì chạy lại). **Không xoá**
`appsettings.Production.json` đang có trên server.

Sau deploy, kiểm tra nhanh: mở `/` thấy tool công khai; nhập một mã NV thật thấy tool của người đó; đăng nhập `/admin` bằng
super admin; mở `/tv` từ một máy trong LAN thấy mã ghép nối. Cài TV và Pi: xem `docs/signage-tv-setup.md`.

### 4. Data Protection keys

Cookie đăng nhập (NV và admin) và token chống CSRF của form được ký bằng Data Protection key. Key được lưu ra thư mục cố định,
ngoài thư mục build, nên restart hay deploy lại không làm mọi người bị đăng xuất hay form đang mở bị lỗi 400.

- Mặc định trên Windows: `C:\ProgramData\SigmaHub\DataProtection-Keys`, mã hoá bằng DPAPI của máy (`LocalMachine`).
  Đổi bằng `Hub:DataProtectionKeysDir` (đường dẫn tương đối tính từ thư mục app).
- Tài khoản của app pool (ví dụ `IIS AppPool\<tên pool>`) phải có **quyền ghi** vào thư mục này. Nếu không tự tạo được thì
  tạo sẵn thư mục và cấp quyền Modify cho tài khoản đó.
- Không xoá thư mục key. Xoá key thì mọi phiên đang đăng nhập bị mất (người dùng chỉ cần đăng nhập lại).
- Key mã hoá bằng DPAPI của máy nên không dùng được trên máy khác. Chuyển server thì để app tạo key mới; người dùng đăng nhập lại.

## Cấu hình

Chỉ ghi tên key; giá trị thật không bao giờ commit. File mẫu đầy đủ: `src/SigmaHub.Web/appsettings.example.json`.

| Key | Mô tả |
|---|---|
| `ConnectionStrings:Hub` | SQL Server `svn_pentaho`, dùng khi `HubSqlite` trống |
| `ConnectionStrings:HubSqlite` | Chỉ dùng ở máy dev. Có giá trị thì app chạy SQLite. Server phải để trống |
| `Viindoo:Url`, `:Db`, `:Login`, `:Password` | Kết nối Viindoo, cùng cấu trúc với toast. Chỉ đọc |
| `Hub:SuperAdmins[i]:EmployeeCode`, `:Password` | Super admin (không xoá được qua giao diện). Sửa file không cần restart |
| `Hub:TimeZone` | Mặc định `Asia/Ho_Chi_Minh` |
| `Hub:DataProtectionKeysDir` | Thư mục lưu Data Protection key. Trống thì dùng mặc định ở mục Deploy |
| `Hub:DevSeed` | Chỉ dev: chèn tool mẫu vào DB SQLite trống |
| `Signage:StoragePath` | Thư mục lưu file trình chiếu. Trống: `C:\ProgramData\SigmaHub\Media` (Windows), `<app>/media` (máy khác) |
| `Signage:MaxFileMb`, `:MaxTotalGb` | Giới hạn mỗi file (mặc định 500 MB) và tổng thư viện (mặc định 50 GB) |
| `Signage:AllowedNetworks` | Dải mạng / IP được mở `/tv` và file trình chiếu không cần đăng nhập. Danh sách rỗng = các dải mạng nội bộ; `"*"` = mọi nơi |

Thêm key mới thì phải thêm vào `appsettings.example.json` trong cùng commit.
