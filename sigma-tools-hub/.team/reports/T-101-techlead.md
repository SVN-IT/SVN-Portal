# T-101 — techlead — DONE (approve)

## Đã làm
- Review branch `feat/T-101-skeleton`, 5 commit từ `fe94c1a` tới `6cca5b9`. Đọc toàn bộ file không phải Vuexy: csproj, sln, Program.cs, `Data/*`, `Features/*`, `Shared/*`, `.gitignore`, `appsettings.example.json` và tests.
- Đối chiếu với `T-101.md`, dòng T-101 trong bảng task (`T-002-techlead.md`, đã sửa theo D17), overview, conventions, ADR-001..005 và D16–D19.
- Không sửa code.

## Kết quả kiểm tra (tự chạy lại trên branch)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test` | `Passed! - Failed: 0, Passed: 31, Skipped: 0, Total: 31` |
| `dotnet format --verify-no-changes` | exit 0 |
| `dotnet publish src/SigmaHub.Web -c Release -o <scratchpad>` | Thư mục publish có `appsettings.json` và `appsettings.example.json`, không có `*.db` hay `keys/` (**đúng D17**). Đã xoá thư mục publish sau khi kiểm |
| So sánh SHA từng file `wwwroot/themes/vuexy` với toast | **Giống hệt** (30 file). Không có thay đổi hay file lạ |
| `git ls-files` | Không track `appsettings.json`, `*.db` hay `keys/`. Có 28 file ngoài Vuexy, đúng danh sách trong report của Dev |
| Quét secret trên mọi commit (`git grep` theo password, connection string, api key, private key) | Có 2 match, đều vô hại: `DATA_API_KEY` trong `bootstrap.js` của Bootstrap, và chuỗi `"Password="` trong assert của `ProjectLayoutTests.cs:61`. **Không có secret** |

## Đối chiếu acceptance criteria của T-101
- [x] Build và test pass. `/` render layout portal, không có sidebar (`SmokeTests`).
- [x] `/admin/account/login` render layout admin không có menu, có antiforgery.
- [x] CSS và JS Vuexy được serve. Link không còn `~/`. Dưới PathBase `/hub` link vẫn đúng (test riêng).
- [x] Không có `Controllers/`, `Views/`, `Areas/` (có test). Feature folder và view location đúng overview §2.
- [x] `.gitignore` có `publish/`, `*.zip`, `src/SigmaHub.Web/appsettings.json` (có test).
- [x] D17: không đặt `CopyToPublishDirectory=Never`, `appsettings.json` được publish.
- [x] Data Protection giống toast: app name `SigmaHub`, `Hub:DataProtectionKeysDir`, DPAPI trên Windows.
- [x] EF switch giữa SQLite và SQL Server, history `Hub__EFMigrationsHistory` (dbo). `DesignTimeDbContextFactory` không kết nối DB.
- [x] `HubClock` có `Freeze` cho test (overview §11). `DevSqlite` rút gọn đúng ADR-001.
- [x] `appsettings.example.json` có đủ key ở overview §9, secret để rỗng (có test).
- [x] Chỉ dùng các package đã chốt.

Test có ý nghĩa: test bao được các AC kể cả trường hợp sub-path. Test `DevSqlite` kiểm cả backup, giữ 5 bản sao lưu và trường hợp thiếu `.schema`. Test `HubClock` kiểm múi giờ, tên Windows và tên sai.

## Findings
| # | File:line | Mức | Vấn đề | Đề xuất |
|---|---|---|---|---|
| 1 | `tests/SigmaHub.Tests/HubFactory.cs:7-8, 16-26` | minor | Comment ghi "developer's appsettings.json never leaks into tests", nhưng `WebApplicationFactory` vẫn nạp `src/SigmaHub.Web/appsettings.json` của máy dev. Chỉ những key được `UseSetting` mới bị ghi đè. Key nào không set (ví dụ `Hub:SuperAdmins:1..n`, `Logging`) vẫn lấy từ file của máy. Hiện chưa gây lỗi, nhưng từ T-106 test admin có thể pass hoặc fail khác nhau tuỳ máy (ví dụ super admin thừa ở chỉ số 1 lấy từ file dev). | Trong `ConfigureWebHost` thêm `ConfigureAppConfiguration((_, c) => { /* remove JsonConfigurationSource for appsettings*.json */ })`, hoặc xoá hết source rồi add lại in-memory. Có thể làm ở T-106; hạn chót là trước khi T-106 có test super admin. Sửa comment cho đúng thực tế |
| 2 | `src/SigmaHub.Web/Program.cs:83` | minor | `/error` chỉ map `GET`. `UseExceptionHandler` chạy lại pipeline bằng **method gốc**, nên lỗi ở POST (form và API admin từ T-106 trở đi) sẽ không vào được handler. Middleware khi đó ném lại lỗi gốc và trả 500 trống, không có thông báo. Toast cũng có lỗi này. | Đổi thành `app.Map("/error", () => Results.Problem(...))` để nhận mọi method. Có thể làm cùng T-104 hoặc T-106 |
| 3 | `src/SigmaHub.Web/Shared/_Layout.cshtml:12-13, 43` | nit | Link `~/admin`, `~/admin/tools`, `~/admin/admins` hiện trả 404 (Dev đã ghi trong report). | Chấp nhận. Route có ở T-106/T-107/T-109 |
| 4 | `src/SigmaHub.Web/appsettings.example.json:28-33` | nit | Phần tử `SuperAdmins[0]` có mã và mật khẩu rỗng. Chép sang `appsettings.json` thì sẽ có 1 entry rỗng. | T-106: `AdminAuth` phải bỏ qua entry có mã hoặc mật khẩu rỗng (ADR-004 đã ghi "mật khẩu rỗng thì không đăng nhập được"), và có test cho trường hợp này |
| 5 | `src/SigmaHub.Web/Data/HubClock.cs:33` | nit | `Freeze` là static và dùng chung cả process. Hiện các test gọi `Freeze` đã nằm trong collection `HubClock` (không chạy song song), nhưng test integration tương lai (T-104, sliding 12 giờ) dùng `Freeze` sẽ chạy song song với `SmokeTests`. | Quy ước: test nào dùng `Freeze` thì phải ở `[Collection(HubClockCollection.Name)]`. Sẽ nhắc ở review T-104 |

Không có finding mức blocker hay major.

## Câu hỏi / rủi ro / việc còn lại
- `CLAUDE.md`, `docs/` và `.team/` vẫn chưa được track trong git (Dev cố ý không commit). PM quyết định commit ở đâu và khi nào, nên làm trước khi merge để repo có docs đã duyệt.
- Finding 1 và 2 nên đưa vào ghi chú kỹ thuật của T-104 hoặc T-106 để Dev không quên.

STATUS: DONE T-101
