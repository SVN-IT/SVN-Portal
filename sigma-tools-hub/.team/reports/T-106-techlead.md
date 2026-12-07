# T-106 — techlead — DONE (approve sau re-review)

## Đã làm
- Review 3 commit `8cb8f20`..`e966e2e` trên worktree `../sigma-tools-hub-techlead`, checkout ở chế độ detached tại `e966e2e`. Không đụng repo chính.
- Đọc `AdminAuth`, `SuperAdminOptions`, `AccountController`, `Login.cshtml`, `ChangePassword.cshtml`, phần sửa trong `Program.cs`/`_Layout`, `HubFactory` và các test mới.
- Không sửa code.
- Chốt 2 câu Dev hỏi và ghi vào **ADR-004** (xem mục "Quyết định"). Cũng ghi vào ADR-004 2 thay đổi tương ứng với finding 1 và 3.

## Kết quả kiểm tra (tự chạy trong worktree, tại `e966e2e`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test`, lần 1 | `Passed! - Failed: 0, Passed: 203, Skipped: 0, Total: 203` (9 s) |
| `dotnet test`, lần 2 | `Passed! - Failed: 0, Passed: 203, Skipped: 0, Total: 203` (8 s) |
| `dotnet format --verify-no-changes` | exit 0 |
| `git log -p` tìm dòng log mới trong `src` | Không có lời gọi log nào mới. Không bật `EnableSensitiveDataLogging` |

## Điều kiện approve: `HubFactory` không đọc `appsettings.json` của máy dev
**Đạt.** Đã làm từ T-105 (`cfc13b9`) và tôi đã xác nhận ở review T-105 bằng một `appsettings.json` "bẩn".
Ở task này có thêm test `SmokeTests.Machine_appsettings_files_are_not_loaded`, kiểm `Hub:SuperAdmins:0` lấy từ `HubFactory` và `:1` là null.

## Đã kiểm, đạt
- **PasswordHasher:**
  - Dùng `PasswordHasher<HubAdmin>` (Identity v3, PBKDF2, có salt), đăng ký singleton.
  - Mã không có trong DB thì vẫn verify với một hash giả, để thời gian phản hồi gần giống trường hợp sai mật khẩu.
  - `SuccessRehashNeeded` thì băm lại và **không** đổi stamp. Đúng.
- **Không log mật khẩu:** `AdminAuth` và controller không ghi log. EF không bật ghi giá trị tham số. Dev đã grep log khi chạy app thật: không có mật khẩu.
- **So sánh mật khẩu trong config:** `FixedTimeEquals` trên SHA-256 của 2 chuỗi, nên không lộ cả độ dài lẫn nội dung (`AdminAuth.cs:194-196`).
- **Security stamp của admin DB:**
  - `PasswordChangedAt.Ticks`, được kiểm trong `OnValidatePrincipal` (`AdminAuth.cs:137-146`).
  - `SetPassword` đảm bảo stamp luôn đổi, kể cả khi 2 lần đổi trùng tick.
  - Đổi mật khẩu thì cấp lại cookie cho phiên hiện tại. Các phiên khác bị đá (có test).
- **Xoá admin hoặc gỡ super admin khỏi config:** bị đá ở request kế tiếp, đọc live qua `IOptionsMonitor` (có test).
- **Throttle admin:**
  - 5 lần sai trong 15 phút theo key `admin:<RemoteIp>:<mã>` thì khoá 5 phút. Bị khoá thì trả `Throttled` kể cả khi mật khẩu đúng.
  - Đăng nhập đúng thì reset bộ đếm. Mã khác cùng IP không bị ảnh hưởng. Không đọc `X-Forwarded-For` (PM-6).
- **Đúng spec:**
  - AC-18: một thông báo chung cho 5 trường hợp sai.
  - AC-39: mã có trong config thì chỉ dùng mật khẩu config.
  - AC-38: super admin không đổi mật khẩu được, kể cả khi POST thẳng.
  - AC-46/47/48: admin nghỉ việc, Viindoo lỗi, super admin không phụ thuộc Viindoo.
  - T-101 finding 4: entry mã hoặc mật khẩu rỗng bị bỏ qua.
- **Antiforgery:** login, logout và đổi mật khẩu đều kiểm token (login thiếu token trả 400, có test).
- **Chống open redirect:** `returnUrl` phải qua `Url.IsLocalUrl` (`https://evil`, `//evil` bị đổi về `/admin`).
- **Cookie admin:** HttpOnly, SameSite=Lax, không persistent. View encode mã và `returnUrl`, không điền lại mật khẩu.

## Quyết định 2 câu hỏi của Dev (đã ghi vào ADR-004)
- **(a) Cửa sổ đếm 15 phút: đồng ý.** Nếu cửa sổ chỉ 5 phút, kẻ dò có thể thử 4 lần mỗi 5 phút mà không bao giờ bị khoá. 15 phút vẫn đúng tinh thần D18 ("5 lần sai thì khoá 5 phút"). Giữ `AdminAuth.Policy` như hiện tại.
- **(b) Kiểm "còn active trên Viindoo": kiểm ở mỗi request admin, chỉ đọc cache, Viindoo lỗi thì cho qua.**
  Áp dụng cho admin DB trong `IsStillValidAsync`, gọi `EmployeeDirectory.FindAsync`. Cache 1 giờ nên không tốn thêm lời gọi Viindoo.
  - Viindoo đọc được mà không có mã: bị đá.
  - Viindoo không đọc được: cho qua, như AC-47.
  - Super admin không bị kiểm.
  - Lý do: cookie admin trượt 8 giờ **không có trần**. Admin đã nghỉ việc mà vẫn mở trang hằng ngày thì phiên sống mãi, trái D11.

## Findings
| # | File:line | Mức | Vấn đề | Đề xuất |
|---|---|---|---|---|
| 1 | `src/SigmaHub.Web/Features/Account/AdminAuth.cs:114, 141-142` | **major** | Stamp của super admin để rỗng, và `IsStillValidAsync` chỉ kiểm mã còn trong config. Hệ quả: khi **đổi mật khẩu super admin** trong config (ví dụ vì mật khẩu bị lộ), phiên của người đang giữ mật khẩu cũ **không bị đá**. Cookie trượt 8 giờ không có trần, nên phiên đó sống mãi nếu người đó vẫn dùng. Cách duy nhất để đá là gỡ mã khỏi config. Đây là lỗi trong thiết kế ADR-004 bản cũ (tôi chịu trách nhiệm), Dev làm đúng spec lúc đó; ADR-004 đã sửa. | Stamp của super admin = 16 ký tự hex đầu của `SHA256(mật khẩu trong config)`. Gán lúc đăng nhập (`Identity(..., stamp)`). Trong `IsStillValidAsync` so lại với stamp tính từ `ValidEntries()` hiện tại. Thêm test: đăng nhập super admin, đổi `Hub:SuperAdmins:0:Password` (qua `IOptionsMonitor`, giống test gỡ super admin đang có), thì request kế tiếp bị đá; đăng nhập bằng mật khẩu mới thì được |
| 2 | `src/SigmaHub.Web/Features/Account/AdminAuth.cs:137-146` | **major** | Theo quyết định (b): admin DB nghỉ việc trên Viindoo mà đang có phiên thì không bị đá. Lý do giống finding 1: phiên trượt không có trần. | Trong nhánh admin DB của `IsStillValidAsync`, sau khi kiểm stamp: `var (emp, available) = await directory.FindAsync(code); return !available \|\| emp != null;`. Thêm 2 test: mã bị gỡ khỏi stub thì request kế tiếp bị đá; Viindoo lỗi thì vẫn còn phiên |
| 3 | `src/SigmaHub.Web/Features/Account/AdminAuth.cs:161-162` | minor | Nhập sai mật khẩu hiện tại ở màn Đổi mật khẩu không bị throttle. Người chiếm được phiên (ví dụ máy để quên) có thể dò mật khẩu không giới hạn, rồi đổi mật khẩu và chiếm luôn tài khoản. | Sai mật khẩu hiện tại thì `throttle.RecordFailure(ThrottleKey(code), Policy)`. Đang bị khoá thì trả trạng thái mới `Throttled` và hiện "Thử lại sau ít phút". Thêm 1 test |
| 4 | `src/SigmaHub.Web/Features/Account/AdminAuth.cs:109-115` | nit | Nhánh super admin chỉ tính SHA-256 (nhanh), còn nhánh admin DB chạy PBKDF2 (chậm). Kẻ dò có thể đoán mã nào là super admin dựa vào thời gian phản hồi. Ảnh hưởng thấp, vì mã NV không phải bí mật. | Không bắt buộc. Nếu muốn thì ở nhánh super admin gọi thêm `hasher.VerifyHashedPassword(new HubAdmin(), DummyHash, password)` và bỏ kết quả |
| 5 | `src/SigmaHub.Web/Features/Account/AdminAuth.cs:88` | nit | Mã sai định dạng vẫn tạo một key throttle riêng theo chuỗi đã nhập, nên số key trong RAM không có giới hạn. Đây là rủi ro DoS bộ nhớ ở mức nhỏ. | Mã sai định dạng thì dùng key cố định `admin:<ip>:invalid` |

## Vì sao CHANGES_REQUESTED
Finding 1 và 2 là lỗ hổng vòng đời phiên admin. Cả hai sửa được bằng vài dòng trong chính `AdminAuth.IsStillValidAsync`, kèm khoảng 3 test.
Nên sửa luôn trong T-106 thay vì để task khác, vì T-109 (quản lý admin) sẽ dựa trên đúng cơ chế này. Finding 3 nên sửa cùng lúc. Finding 4 và 5 tuỳ Dev.

## Câu hỏi / rủi ro / việc còn lại
- Sau khi Dev sửa, tôi review lại riêng các commit sửa. Không cần review lại toàn bộ branch.
- Trang đích `/admin/tools` vẫn 404 cho tới khi có T-107. QA đã được Dev báo.
- Lưu ý cho T-109: `SetPassword` (đổi stamp) đã sẵn để dùng lại. Xoá admin DB sẽ tự đá phiên nhờ `IsStillValidAsync`.

Kết luận vòng 1 (giữ để đối chiếu): CHANGES_REQUESTED.

## Re-review (vòng sửa)
### Đã làm
- Chỉ review 4 commit sửa: `f0d32b9`, `36d3eb3`, `33726b2`, `29722f1` (diff `e966e2e..29722f1`). Review theo nội dung, nên vẫn áp dụng được khi PM rebase và hash đổi.
- Worktree `../sigma-tools-hub-techlead`, checkout ở chế độ detached tại `29722f1`. Không đụng repo chính.
- 3 file thay đổi: `AdminAuth.cs`, `AccountController.cs` (1 dòng thông báo), `AdminAuthTests.cs` (+6 test). Không sửa code.

### Kết quả kiểm tra (tự chạy trong worktree, tại `29722f1`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test`, lần 1 | `Passed! - Failed: 0, Passed: 209, Skipped: 0, Total: 209` (14 s) |
| `dotnet test`, lần 2 | `Passed! - Failed: 0, Passed: 209, Skipped: 0, Total: 209` (13 s) |
| `dotnet format --verify-no-changes` | exit 0 |
| `git log -p e966e2e..29722f1` tìm lời gọi log mới, `EnableSensitiveDataLogging` | Không có |

### Đối chiếu từng finding
| # | Mức | Kết quả | Ghi chú |
|---|---|---|---|
| 1 | major | **Đã sửa** | `SuperStamp` = 16 hex đầu của SHA-256 mật khẩu config. Gán lúc đăng nhập (`AdminAuth.cs:120`), `IsStillValidAsync` so lại với `ValidEntries()` hiện tại (`:150-151`). Test xác nhận: đổi mật khẩu trong config thì phiên cũ bị đá, mật khẩu cũ bị từ chối, mật khẩu mới vào được. Stamp chỉ nằm trong cookie đã mã hoá, và là digest rút gọn chứ không phải mật khẩu (có test). Đúng ADR-004 |
| 2 | major | **Đã sửa** | Nhánh admin DB kiểm stamp trước, rồi `FindAsync` và trả `!available \|\| employee != null` (`:154-160`). Đúng quyết định (b) trong ADR-004: chỉ đọc cache, Viindoo lỗi thì giữ phiên, super admin không bị kiểm. Có 2 test: nghỉ việc thì bị đá (bản ghi admin vẫn còn), Viindoo lỗi thì vẫn còn phiên |
| 3 | minor | **Đã sửa** | Đổi mật khẩu dùng chung key `(IP, mã)` với form login. Đang khoá thì trả `Throttled` trước khi verify, sai thì `RecordFailure` (`:178-185`). Test: 5 lần sai thì khoá, kể cả mật khẩu đúng; login cùng mã cũng bị khoá; sau 5 phút vào lại được |
| 4 | nit | **Đã sửa** | Nhánh super admin chạy thêm `VerifyHashedPassword(DummyHash)` và bỏ kết quả (`:116`), chạy trước khi so mật khẩu nên cả đúng lẫn sai đều tốn cùng một lượng PBKDF2. Không có test thời gian: chấp nhận |
| 5 | nit | **Đã sửa** | Mã sai định dạng dùng chung key `admin:<ip>:invalid` (`:91`). Có test. Không ảnh hưởng key của mã hợp lệ cùng IP (test đăng nhập DB admin sau đó vẫn được) |

### Finding mới
Không có finding mức blocker, major hay minor. Ghi nhận 2 điểm, không cần sửa:
- Mỗi request admin gọi `EmployeeDirectory.FindAsync`. Khi cache 1 giờ hết hạn thì request admin đầu tiên chịu lần tải lại, tối đa khoảng 10 giây nếu Viindoo treo. Đây là cùng hành vi với trang chính, và đúng là cái giá đã chấp nhận trong quyết định (b).
- Đổi mật khẩu thành công không `Reset` bộ đếm throttle. Không sao, vì bộ đếm tự hết sau 15 phút.

### Việc PM cần xử lý (phát hiện trong report của Dev, không thuộc review code)
- Dev báo trong thư mục repo chính có một thay đổi chưa commit, **không phải của Dev**: `db/scripts/001_Init.sql`, tên FK bị đổi thành `FK_Hub_ToolArccess_Hub_Tool_ToolId`. Dev đã cất vào `git stash` (`stash@{0}`).
- **Tech Lead không sửa file này.** Tôi chỉ dùng worktree riêng và không ghi vào `db/scripts/`.
- Đây là lỗi gõ nhầm, làm script lệch với migration (ở T-102 tôi đã diff script với bản sinh lại thì khớp hoàn toàn).
- Đề xuất: PM hỏi agent nào đã sửa. Nếu đúng là nhầm thì drop stash đó. Không đưa thay đổi này vào commit nào.

### Kết luận
Cả 5 finding đã được xử lý đúng như đề xuất, có test cho các phần sửa có thể test được. **Approve T-106.**
Sau khi PM rebase lên main mới, chỉ cần chạy lại build/test/format. Không cần review lại nếu rebase không có conflict ở `Features/Account/`.

STATUS: DONE T-106
