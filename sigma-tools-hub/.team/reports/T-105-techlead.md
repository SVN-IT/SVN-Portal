# T-105 — techlead — DONE (approve)

## Đã làm
- Review 5 commit `cfc13b9`..`d864606`. PM ghi 4 commit, nhưng thực tế có thêm `cfc13b9` (sửa `HubFactory`).
  Review trên worktree `../sigma-tools-hub-techlead`, checkout ở chế độ detached tại `d864606`. Không đụng repo chính.
- Đọc `ToolVisibility`, `ToolPalette`, `DevSeed`, `Index.cshtml`, `PortalController`/`PortalViewModel`, `Program.cs`, `site.css`, `portal.js`, `api.js`, `HubFactory`, `appsettings.example.json` và các test mới.
- Không sửa code.

## Kết quả kiểm tra (tự chạy trong worktree, tại `d864606`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test`, lần 1 | `Passed! - Failed: 0, Passed: 173, Skipped: 0, Total: 173` (4 s) |
| `dotnet test`, lần 2 | `Passed! - Failed: 0, Passed: 173, Skipped: 0, Total: 173` (4 s) |
| `dotnet format --verify-no-changes` | exit 0 |
| `dotnet test` với `appsettings.json` "bẩn" trong worktree: `Hub:DevSeed = true` và 2 super admin giả. Đã khôi phục file sau khi chạy | `Passed! … 173` |
| `grep` các chuỗi `EmployeeDirectory`, `AuthenticateAsync`, `HubEmployee`, `FindFirst`, `signin_at` trong `src/` (trừ `Features/Viindoo/` và `EmployeeAuth.cs`) | Chỉ có dòng đăng ký DI và 1 dòng comment trong `Program.cs` |

Lần chạy thứ ba xác nhận T-101 finding 1 **đã được sửa thật**: test không còn bị file của máy dev chi phối.

## Kiểm tra đặc biệt
- **ToolVisibility (ADR-003, AC-30): đạt.**
  - `ToolVisibility.cs:28-39` là 1 query EF:
    - Anonymous: `IsActive && IsPublic`.
    - NV: `IsActive && (IsPublic || Any(employee=code) || Any(department=id))`.
  - Dùng `Any` nên mỗi tool chỉ ra 1 lần. Phòng ban so đúng id (có test: phòng ban 50 không khớp 5). NV không có phòng ban thì bỏ điều kiện phòng ban.
  - Hàm chỉ nhận `CurrentEmployee?`, không biết NV được xác thực thế nào (ADR-005).
  - Có test cho cả query lẫn kết quả đã nhóm.
- **XSS: đạt.**
  - URL, tên và nhóm đều được Razor encode, cả trong attribute (`href`, `data-name`, `title`) lẫn trong text.
  - `javascript:`, `data:`, đường dẫn tương đối và `file:` bị lọc bởi `IsSafeUrl` (`Uri.TryCreate` absolute + scheme phải là http/https) trước khi render.
  - Class màu chỉ lấy từ danh sách 12 màu. Icon phải khớp regex `^tabler-[a-z0-9-]{1,40}$`.
  - JS không dùng `innerHTML`: thông báo lỗi gán bằng `textContent`, tìm kiếm chỉ đọc qua `getAttribute`.
- **Timer trong `portal.js`: đạt.**
  - Thời gian rảnh tính theo mốc `Date.now() − max(mốc của tab, localStorage)`, không đếm tick. Kiểm mỗi 15 giây và khi có `visibilitychange`/`focus`.
  - Tab quay lại sau khi quá hạn thì sự kiện đầu tiên gọi `check()` và thoát, không gửi touch (dòng 102).
  - `/touch` throttle đầu + cuối 1 phút đúng như ADR-002 (dòng 111-129):
    - Đủ 1 phút thì gửi ngay. Chưa đủ thì hẹn 1 lần gửi bù tại `lastTouch + 1 phút`.
    - Lần gửi bù chỉ chạy khi có thao tác mới (`activitySinceTouch`) và bị bỏ khi tab đang `leaving`.
    - Nhận 401 thì reload.
  - Nhiều tab dùng `hub.lastActivity` và `hub.sessionChanged`, nghe sự kiện `storage`.
  - Mọi lần đọc và ghi `localStorage` đều nằm trong try/catch (dòng 20-25), lỗi thì quay về đếm theo tab.
  - Dev có kiểm bằng harness node (11/11), harness không commit. Tôi đọc code và thấy khớp với các kịch bản đó.
- **Seed dev: đạt.**
  - Chỉ chạy khi `ConnectionStrings:HubSqlite` có giá trị **và** `Hub:DevSeed = true` (`Program.cs`).
  - Bản thân `DevSeed.Run` cũng throw nếu không phải SQLite (có test). Bảng đã có dữ liệu thì không chạy.
  - File example để `false` (có test). URL mẫu là `example.com`, không có dữ liệu thật.
  - Theo D17, `appsettings.json` được publish. Nhưng server để trống `HubSqlite`, nên seed không bao giờ chạy trên server.
- **T-104 finding 3: đạt.** Không có code nào ngoài `EmployeeAuth` nhận diện NV. `PortalController` chỉ gọi `EmployeeAuth`, rồi truyền `state.Employee` cho `ToolVisibility`.

## Findings
| # | File:line | Mức | Vấn đề | Đề xuất |
|---|---|---|---|---|
| 1 | `tests/SigmaHub.Tests/PortalGridTests.cs` | minor | Chưa có test cho trường hợp tên tool hoặc tên nhóm chứa ký tự HTML (`<script>`, `"`). Hiện được bảo vệ nhờ Razor encode mặc định, nhưng chưa có test chặn hồi quy. Ví dụ sau này ai đó đổi sang `Html.Raw` để hiện tên có định dạng thì sẽ không có test nào báo. | Thêm 1 test vào `PortalGridTests`: tool có `Name = "<script>x</script>"` và `GroupName = "\"><b>"`, kiểm HTML chỉ chứa dạng đã encode. Làm ở T-107 (cùng lúc với validate input admin) là được |
| 2 | `src/SigmaHub.Web/wwwroot/js/portal/portal.js:131-142` | nit | Khi nhiều tab cùng rảnh, mỗi tab có thể tự gọi `/leave` trong vòng 15 giây, vì `check()` không đọc `hub.sessionChanged` trước khi gọi. ADR-002 ghi là chỉ 1 tab gọi. Thực tế vô hại: `/leave` không thay đổi gì nếu gọi lại, và thông báo vẫn đúng. | Chấp nhận. Nếu muốn: trong `leave()`, nếu `hub.sessionChanged` mới ghi trong vòng 15 giây thì chỉ reload |
| 3 | `src/SigmaHub.Web/wwwroot/js/portal/portal.js:31` | nit | Regex bỏ dấu viết bằng ký tự tổ hợp literal (`/[̀-ͯ]/g`). Nếu file bị lưu sai encoding thì regex sẽ hỏng mà khó nhìn ra. | Đổi thành `/[̀-ͯ]/g` |
| 4 | `src/SigmaHub.Web/Features/Portal/ToolVisibility.cs:63` | nit | So nhóm bằng `OrdinalIgnoreCase` chạy trên chuỗi chưa chuẩn hoá Unicode. "Sản xuất" dạng NFC và dạng NFD (dán từ nguồn khác) sẽ thành 2 nhóm. | T-107: chuẩn hoá `GroupName` về NFC (`string.Normalize()`) khi lưu. Không cần sửa ở portal |
| 5 | commit `cfc13b9` | nit | Commit này không build được độc lập (Dev đã ghi), vì dùng `DevSeed.ConfigKey` của commit sau. Từ HEAD thì build bình thường. | Chấp nhận nếu PM merge cả branch. Nếu PM cần bisect được thì nhờ Dev đổi thứ tự commit |

Không có finding mức blocker hay major.

## Câu hỏi / rủi ro / việc còn lại
- `ToolPalette` hiện chỉ có phần màu. T-107 thêm danh sách icon chọn sẵn vào cùng file và dùng lại `SafeIcon`/`SafeColor`. Validate ở API phải chặt hơn: icon phải thuộc danh sách, không chỉ khớp regex.
- Mã màu hex do Dev chọn: không cần đổi. Nếu user muốn đúng palette của Odoo thì chỉ sửa `site.css`.
- Harness JS của Dev: đề xuất PM hỏi QA có muốn đưa vào `tests/` không, vì thư mục này do QA sở hữu.
- Kiểm thủ công timer và nhiều tab vẫn cần Viindoo thật (phải có user cho phép) hoặc e2e có stub. QA quyết định.

STATUS: DONE T-105
