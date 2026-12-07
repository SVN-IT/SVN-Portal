# T-104 — techlead — DONE (approve)

## Đã làm
- Review 5 commit `d1dca9a`..`c75b0b5` trên worktree `../sigma-tools-hub-techlead`, checkout ở chế độ detached tại `c75b0b5`. Không đụng repo chính.
- Đọc `EmployeeAuth`, `LoginThrottle`, `PortalController`, `PortalViewModel`, `Index.cshtml`, `HubClock` (thêm `TimeProvider`), `CachedDirectory`/`DirectoryResult` (Q11), `ViindooRpc` (timeout), `Program.cs` và các test mới.
- Không sửa code.
- Docs tôi sở hữu đã cập nhật:
  - ADR-005: chữ ký `GetCurrentAsync` đổi sang `EmployeeState` có thêm `Revoked`, thêm `TouchAsync`. **Đồng ý** với đề xuất của Dev.
  - ADR-002: cookie được cấp lại ở mọi request. Thêm quy tắc `/touch` mới cho T-105, chi tiết ở mục AC-14b bên dưới.
  - overview §5: 1 dòng tương ứng.

## Kết quả kiểm tra (tự chạy trong worktree, tại `c75b0b5`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test`, lần 1 | `Passed! - Failed: 0, Passed: 134, Skipped: 0, Total: 134` (3 s) |
| `dotnet test`, lần 2 | `Passed! - Failed: 0, Passed: 134, Skipped: 0, Total: 134` (3 s). Không thấy flaky |
| `dotnet format --verify-no-changes` | exit 0 |
| `git log -p c151312..HEAD` quét secret và URL thật | Không có |

## Kiểm tra đặc biệt
- **ADR-005, một điểm xác thực duy nhất: đạt.**
  - Chỉ `EmployeeAuth.cs` gọi `SignIn`, `SignOut` và `Authenticate` với scheme `HubEmployee`, và chỉ file này đọc claim `code`/`signin_at`. `Program.cs` chỉ đăng ký scheme.
  - `PortalController` chỉ gọi `EmployeeAuth`. Controller không gọi `EmployeeDirectory`.
  - Có test kiến trúc `EmployeeAuthTests.cs:24-43` chặn chuyện này.
  - Thêm mật khẩu sau này vẫn đúng như ADR mô tả: thêm 1 bảng, sửa `VerifyAsync`, thêm 1 ô vào form.
- **Cookie sliding 10 phút, trần 12 giờ: đạt.**
  - `ExpireTimeSpan = 10 phút`, `SlidingExpiration`, `IsPersistent = true`. Cookie `HttpOnly`, `SameSite=Lax`.
  - `OnValidatePrincipal` (`EmployeeAuth.cs:69-80`) từ chối khi thiếu `signin_at` hoặc đã quá 12 giờ. Claim này nằm trong cookie đã mã hoá bằng Data Protection, nên client không sửa được.
  - `ShouldRenew = true` ở mọi request, nên server hết hạn đúng 10 phút sau request cuối.
  - `TimeProvider = HubClock.TimeProvider`, nên test giả lập được thời gian thật cho cookie. Có test cho cả 3 mốc: 10 phút 1 giây, 9 phút 50 giây ×3, 12 giờ ± 1.
- **Throttle (D18, PM-6): đạt.**
  - `ThrottlePolicy.Enter` = 20 lần trong 5 phút, khoá 2 phút.
  - Chỉ mã `NotFound` bị đếm. Sai định dạng, Viindoo lỗi hay mã đúng đều không bị tính.
  - Key là `enter:<RemoteIpAddress>`, không đọc `X-Forwarded-For` (có test giả mạo header).
  - Thời gian lấy từ `HubClock`, có `lock` theo từng entry.
- **Antiforgery: đạt.**
  - `/enter`, `/leave` và `/touch` đều có `[ValidateAntiForgeryToken]`. Thiếu token thì trả 400 (có test).
  - `HubEmployee` không phải scheme mặc định, nên `HttpContext.User` không đổi khi NV vào hoặc ra. Token antiforgery vì vậy không bị vô hiệu sau `/enter`. Đây là điểm đúng, không phải tình cờ.
- **Finding cũ:**
  - **T-101 #2: đã sửa.** `app.Map("/error")` nhận mọi method, có test GET và POST.
  - **T-103 #1: đã sửa.** `ViindooRpc.RequestTimeout = 10 giây`. Lần tải đầu tiên bị timeout làm dừng cả lượt tải, nên trang chờ khoảng 10 giây là tối đa. Có test với stub treo 30 giây, timeout 300 ms: `GET /` trả về dưới 5 giây và có cảnh báo.
  - **T-101 #5: đã làm.** Test dùng `Freeze` đều nằm trong collection `HubClock`.
  - **T-101 #1** (`HubFactory` vẫn nạp `appsettings.json` của máy dev): **chưa làm**. Hạn chót vẫn là T-106.
- **`d1dca9a`, đọc rỗng thì coi là unavailable (Q11): đạt.** Kết quả rỗng được cache là unavailable trong 1 phút và có log warning. Test cũ đã được thay đúng chỗ. Thay đổi này nằm trên code T-103 đã approve, nên tôi xác nhận cho phép thay đổi đó.
- **Mã hoá HTML:** `WebEncoderOptions(UnicodeRanges.All)` chỉ thôi đổi tiếng Việt thành `&#x...;`. `HtmlEncoder` vẫn luôn encode `< > & ' "` (có test `Echoed_digits_are_html_encoded`). Phần digits được trả lại chỉ khi dài tối đa 4 ký tự. Chấp nhận.

## Sai lệch AC-14b (`/touch` mỗi 2 phút): đề xuất cho T-105
**Vấn đề:** nếu chỉ throttle ở đầu (gửi khi lần trước cách hơn 2 phút), lần touch cuối có thể xảy ra **trước** thao tác cuối tới 2 phút.
Server khi đó hết hạn sớm, trong khoảng [cuối + 8, cuối + 10] phút. Hậu quả là người dùng rảnh khoảng 8–10 phút rồi quay lại thao tác sẽ bị 401 và thoát sớm.

**Quyết định (đã ghi vào ADR-002), Dev làm ở T-105:**
- **Throttle cả đầu lẫn cuối, chu kỳ 1 phút.**
  - Có thao tác và lần touch trước cách ≥ 1 phút thì gửi ngay.
  - Nếu chưa đủ 1 phút thì hẹn **1 lần gửi bù** tại `lastTouch + 1 phút`, chỉ khi có thao tác mới sau lần touch trước.
- Kết quả: lần touch cuối luôn **sau** thao tác cuối. Hạn ở server nằm trong [cuối + 10, cuối + 11] phút, không bao giờ sớm hơn timer client.
  Timer client vẫn quyết định đúng mốc 10 phút và gọi `/leave`. Tab bị đóng thì server có thể giữ cookie lâu hơn tối đa 1 phút. Chấp nhận, vì vẫn đạt AC-15 trong sai số 1 phút; QA ghi chú khi kiểm.
- Gọi `/leave` thì huỷ lần gửi bù. Nhận 401 thì reload.
- Mốc touch có thể dùng chung giữa các tab qua `localStorage` (giống `hub.lastActivity`) để tránh mỗi tab gửi riêng. Không bắt buộc.
- Test cho T-105:
  - Phía server: đã đủ với T-104.
  - Phía JS: QA kiểm theo kịch bản "thao tác lúc 0:00, 0:30, rảnh 9:45 rồi bấm": vẫn còn phiên.

## Findings
| # | File:line | Mức | Vấn đề | Đề xuất |
|---|---|---|---|---|
| 1 | `tests/SigmaHub.Tests/HubFactory.cs` | minor (đã có từ T-101) | Vẫn nạp `appsettings.json` của máy dev. | Làm ở T-106, trước khi có test super admin. Đây là điều kiện để approve T-106 |
| 2 | `src/SigmaHub.Web/Features/Portal/EmployeeAuth.cs:114-122` | nit | `IsLocked` và `RecordFailure` không nguyên tử: nhiều request song song cùng lúc có thể vượt ngưỡng 20 thêm vài lần. | Chấp nhận. Lần sai tiếp theo vẫn khoá, ảnh hưởng không đáng kể |
| 3 | `tests/SigmaHub.Tests/EmployeeAuthTests.cs:35-40` | nit | Test kiến trúc chỉ dò chuỗi `"HubEmployee"`, `EmployeeAuth.Scheme`, `signin_at`. Nó không bắt được trường hợp có code khác gọi `EmployeeDirectory.FindAsync` để nhận diện NV. Admin (T-108, T-109) được phép gọi directory, nên khó chặn bằng chuỗi. | Tech Lead kiểm điểm này khi review T-105..T-109. Chưa cần sửa test |
| 4 | `src/SigmaHub.Web/Features/Portal/EmployeeAuth.cs:91-96` | nit | Nhập sai (kể cả khi bị khoá hay Viindoo lỗi) sẽ xoá phiên của người trước. Tôi đồng ý đây là hành vi đúng cho máy dùng chung, nhưng REQ chưa ghi. | PM nhờ BA ghi thêm vào REQ (một câu) để QA có căn cứ kiểm |

Không có finding mức blocker hay major.

## Câu hỏi / rủi ro / việc còn lại
- T-105: làm `/touch` theo throttle đầu + cuối 1 phút (ADR-002), timer theo mốc thời gian, nhiều tab dùng `localStorage` (PM-2).
- T-106: phải xử lý finding 1 (`HubFactory`) và thêm `ThrottlePolicy.Admin` (5 lần sai theo IP + mã thì khoá 5 phút).
- Finding 4: PM chuyển cho BA.

STATUS: DONE T-104
