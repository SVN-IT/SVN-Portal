# T-104 — dev — DONE

## Đã làm
Branch `feat/T-104-employee-auth`, tách từ `feat/T-103-viindoo`. Có 5 commit, chưa push:
- `d1dca9a fix: treat empty Viindoo directory reads as unavailable`
- `03f7be2 fix: lower Viindoo request timeout to 10 seconds` (dòng sửa trong `Program.cs` nằm ở commit `c74d557`)
- `cffc91c feat: add LoginThrottle and HubClock time provider`
- `c74d557 feat: add EmployeeAuth and portal enter, leave and touch endpoints`
- `c75b0b5 test: cover employee session, throttle and slow Viindoo`

### EmployeeAuth (`Features/Portal/EmployeeAuth.cs`, ADR-005)
- Đây là điểm duy nhất nhận diện NV. Có `EmployeeCredentials(Code)`, `EmployeeSignInStatus { Ok, InvalidFormat, NotFound, ViindooUnavailable, Throttled }`, `CurrentEmployee`.
- `NormalizeCode`: chấp nhận `0902`, ` 0902 `, `svn 0902`, `SVN0902`, đều ra `SVN0902`. Có chữ cái, không đủ 4 số, quá 4 số hay số full-width thì trả `null`.
- `ConfigureCookie` (Program.cs gọi hàm này):
  - Cookie `HubEmployee`: HttpOnly, SameSite=Lax, persistent (AC-14: đóng mở lại trình duyệt vẫn còn).
  - `ExpireTimeSpan = 10 phút`, sliding.
  - `OnValidatePrincipal`:
    - Thiếu claim `signin_at` hoặc đã quá 12 giờ thì `RejectPrincipal` và `SignOut` (AC-14a).
    - Hợp lệ thì đặt `ShouldRenew = true`, nên cookie được cấp lại ở **mỗi** request.
      Mặc định ASP.NET chỉ cấp lại khi đã qua nửa thời hạn. Như vậy có thể hết hạn sớm tới 5 phút so với "10 phút kể từ thao tác cuối" (AC-14b).
  - `TimeProvider = HubClock.TimeProvider`, để test giả lập được 10 phút và 12 giờ.
- `SignInAsync`, theo thứ tự:
  1. Kiểm định dạng.
  2. Kiểm throttle.
  3. Tra `EmployeeDirectory`: Viindoo không đọc được thì trả `ViindooUnavailable`; không thấy mã thì trả `NotFound` và ghi 1 lần sai vào throttle.
  4. Đúng thì cấp cookie gồm claim `code` và `signin_at`.

  **Mọi lần nhập thất bại đều xoá cookie NV hiện có.** Lý do: máy dùng chung, người sau gõ sai mã thì không được giữ lại nhận diện của người trước.
- `GetCurrentAsync()` trả `EmployeeState(Employee, ViindooAvailable, Revoked)`:
  - Không có cookie: anonymous.
  - Viindoo lỗi: anonymous, giữ cookie, `ViindooAvailable = false` (D2).
  - Mã không còn active: xoá cookie, `Revoked = true`.

  ADR-005 ghi kiểu trả về là tuple 2 phần tử. Tôi thêm `Revoked` để view hiện được "Mã không còn hiệu lực" theo overview §5. Giao diện vẫn giữ một điểm duy nhất.
- `TouchAsync()`: xác thực lại cookie (có renew), trả về còn phiên hay không.

### LoginThrottle (`Data/LoginThrottle.cs`) và `ThrottlePolicy`
- Đếm số lần sai trong một cửa sổ trượt. Đủ ngưỡng thì khoá; hết thời gian khoá thì đếm lại từ đầu.
- Thời gian lấy từ `HubClock`. `IMemoryCache` chỉ dùng để dọn key không dùng nữa.
- Policy dùng chung cho cả `/enter` và admin (T-106 sẽ thêm policy admin).
- `ThrottlePolicy.Enter` = 20 lần sai trong 5 phút thì khoá 2 phút (D18).
- Key là `enter:<RemoteIpAddress>`. **Không đọc `X-Forwarded-For`** (PM-6, có test).
- Chỉ mã không tồn tại mới bị tính. Mã đúng, sai định dạng hay Viindoo lỗi đều không tính.

### PortalController (`Features/Portal/PortalController.cs`), `PortalViewModel`, `Index.cshtml`
- `GET /`:
  - Chưa nhận diện: hiện form `SVN` + ô 4 số (`pattern="\d{4}"`, `inputmode="numeric"`).
  - Đã nhận diện: hiện "Xin chào <tên> (SVN0902)" và nút **Đổi người** màu `btn-warning` ở thanh trên (AC-11).
  - Có cảnh báo khi Viindoo lỗi và thông báo khi mã bị thu hồi.
  - `data-idle-seconds="600"` được render sẵn cho `portal.js` (T-105).
  - Lưới tool vẫn là placeholder, sẽ làm ở T-105.
- `POST /enter`: có antiforgery, PRG về `~/`.
  - Thông báo lỗi qua TempData, hiện dưới ô mã với viền đỏ `is-invalid` (AC-3).
  - Ô mã điền lại giá trị cũ nếu dài tối đa 4 ký tự (Razor encode).
- `POST /leave`: có antiforgery.
  - Có `?idle=true` thì hiện "Đã tự thoát do không thao tác" (dùng cho AC-13 ở T-105).
  - Gọi bằng XHR thì trả 204, còn lại redirect.
- `POST /touch`: có antiforgery. Còn phiên thì trả 204, hết phiên thì 401 (để tab khác biết phiên đã mất, PM-2).
- Câu thông báo đặt thành hằng trong controller:
  - "Nhân viên không tồn tại."
  - "Mã phải gồm đúng 4 chữ số."
  - "Không kiểm tra được mã, thử lại sau"
  - "Nhập sai quá nhiều lần, thử lại sau ít phút."
  - "Mã không còn hiệu lực, vui lòng nhập lại."
  - "Đã tự thoát do không thao tác"

### Sửa theo các ghi chú review
- **T-101 finding 2:** `/error` đổi thành `app.Map` để nhận mọi method. Đã test GET và POST, đều trả 500.
- **T-101 finding 5:** mọi test dùng `HubClock.Freeze` (`PortalTests`, `LoginThrottleTests`) đều nằm trong `[Collection(HubClockCollection.Name)]`.
  Cookie NV đọc giờ từ `HubClock`, nên toàn bộ test integration có đăng nhập NV đều gom vào `PortalTests` trong collection này.
- **T-103 finding 1 (PM bổ sung):**
  - Thêm `ViindooRpc.RequestTimeout = 10 s` và dùng nó trong `Program.cs`, thay cho 30 s.
  - Một lần tải directory dừng ngay ở request đầu tiên bị timeout, nên trang chờ tối đa khoảng 10 giây.
  - `ViindooStub` có thêm `Delay`.
  - Có test: Viindoo treo 30 s, timeout rút xuống 300 ms, thì `GET /` trả về dưới 5 s và hiện cảnh báo. Có test riêng kiểm timeout thật là 10 s.
- **REQ-001 v1.2 Q11:** Viindoo trả rỗng thì coi như không đọc được.
  - Đã sửa ở `CachedDirectory`: kết quả rỗng thành `Available = false` và thử lại sau 1 phút.
  - Nếu không sửa, một lần đọc rỗng sẽ làm mọi mã bị báo "không tồn tại" suốt 1 giờ, và màn admin T-108 sẽ đánh dấu nhầm.
  - **Thay đổi này đụng code T-103 đang review.** Test cũ `Empty_read_is_available_with_no_items` đã được thay bằng test theo Q11.

### Khác
- `Program.cs`:
  - Đăng ký thêm scheme `HubEmployee`, `AddHttpContextAccessor`, `LoginThrottle` (singleton), `EmployeeAuth` (scoped).
  - Cấu hình `WebEncoderOptions` cho phép mọi Unicode, để Razor xuất thẳng tiếng Việt thay vì `&#x...;`. Ký tự HTML đặc biệt vẫn bị encode (có test với `<b>`).
- `HubFactory.Token(html)` dùng để lấy token antiforgery trong test.
- **Không làm:** timer client và `localStorage` nhiều tab (ADR-002 mới, thuộc T-105), lưới tool (T-105).

## File thay đổi
- `src/SigmaHub.Web/Program.cs`
- `src/SigmaHub.Web/Data/HubClock.cs` (thêm `TimeProvider`), `Data/LoginThrottle.cs` (mới)
- `src/SigmaHub.Web/Features/Portal/EmployeeAuth.cs` (mới), `PortalViewModel.cs` (mới), `PortalController.cs`, `Index.cshtml`
- `src/SigmaHub.Web/Features/Viindoo/CachedDirectory.cs`, `DirectoryResult.cs` (Q11), `ViindooRpc.cs` (timeout)
- `tests/SigmaHub.Tests/`: `EmployeeAuthTests.cs`, `LoginThrottleTests.cs`, `PortalTests.cs` (mới); `ViindooStub.cs` (`Delay`), `HubFactory.cs` (`Token`), `EmployeeDirectoryTests.cs` (Q11)

Không thêm dependency.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`, chạy 3 lần liên tiếp để soát test phụ thuộc thời gian. Cả 3 lần: `Passed! - Failed: 0, Passed: 134, Skipped: 0, Total: 134`, khoảng 3 s.
- `dotnet format --verify-no-changes`: exit 0
- Chạy app thật (`dotnet run`, mục Viindoo để trống), dùng curl:
  - `POST /enter digits=0902` trả 302 về `/`.
  - Trang hiện ô mã viền đỏ với "Không kiểm tra được mã, thử lại sau".
  - `POST /error` trả 500.
- Test theo AC (phía server):
  - **AC-3:** mã không tồn tại thì báo lỗi dưới ô mã có `is-invalid` và vẫn anonymous. Thông báo chỉ hiện 1 lần.
  - **AC-4:** server từ chối `12a4`, `123`, `12345`, chuỗi rỗng, và không gọi `hr.employee`.
  - **AC-5:** Viindoo lỗi lúc nhập mã thì có cảnh báo và không nhận diện.
    Đã nhận diện rồi Viindoo mới lỗi thì GET / coi như anonymous, có cảnh báo, giữ cookie; Viindoo hồi lại thì nhận diện lại.
  - **AC-11:** "Đổi người" xoá nhận diện; dạng XHR với `idle=true` trả 204 và hiện thông báo tự thoát.
  - **AC-14:**
    - Cookie persistent và HttpOnly.
    - 10 phút 1 giây không có request thì mất phiên.
    - Mỗi request đẩy hạn thêm 10 phút (3 lần `/touch` cách nhau 9 phút 50 giây).
    - Vẫn thao tác liên tục thì phiên còn ở mốc 12h−1 phút và mất ở mốc 12h+1 giây; lúc đó `/touch` trả 401.
  - **AC-15:** sau khi hết hạn, các lần tải sau vẫn anonymous.
  - **D11 / AC-41:** mã bị gỡ khỏi Viindoo thì phiên bị thu hồi, cookie bị xoá, nhập lại báo "Nhân viên không tồn tại."
  - **D18:** 20 mã sai thì bị khoá, kể cả mã đúng cũng bị chặn. Sau 2 phút thì vào được. Mã đúng lặp lại không bị tính.
  - **PM-6:** đổi `X-Forwarded-For` liên tục vẫn bị khoá.
  - `/enter` thiếu token antiforgery thì trả 400. Gọi `/` khi anonymous không gọi Viindoo.
  - Test kiến trúc: ngoài `EmployeeAuth.cs` và `Program.cs`, không file nào dùng `"HubEmployee"`, `EmployeeAuth.Scheme` hay `signin_at`.
  - `LoginThrottle` có unit test: khoá đúng ngưỡng, mở sau thời gian khoá, lần sai ngoài cửa sổ không bị tính, các key độc lập, `Reset`.

## Hướng dẫn QA
```fish
cd ~/work/sigma-tools-hub; git checkout feat/T-104-employee-auth
dotnet test
cd src/SigmaHub.Web; dotnet run --launch-profile http
```
- Khi `appsettings.json` để trống mục Viindoo: nhập `0902` thì phải hiện "Không kiểm tra được mã, thử lại sau", viền đỏ.
- Nhập `12a4`: trình duyệt chặn vì có `pattern`. Bỏ `pattern` bằng DevTools rồi gửi thì server báo "Mã phải gồm đúng 4 chữ số."
- Kiểm thử với Viindoo thật chỉ được làm khi user cho phép qua PM. Đó là cách duy nhất để kiểm luồng nhận diện thành công trên giao diện thật. Luồng này đã có test tự động qua stub.
- Timer 10 phút phía client và nhiều tab là việc của T-105, chưa có ở task này.

## Câu hỏi / rủi ro / việc còn lại
- **Sai lệch còn lại của AC-14b:** server tính 10 phút từ **request cuối**. `portal.js` (T-105) chỉ gửi `/touch` tối đa 2 phút một lần, nên server có thể hết hạn sớm hơn thao tác cuối tới khoảng 2 phút.
  Đề xuất T-105 gửi `/touch` dày hơn (ví dụ 1 phút), hoặc chấp nhận sai lệch này. Tech Lead quyết định.
- **Thay đổi Q11 nằm trên code T-103.** Nếu review T-103 yêu cầu sửa và phải rebase thì cần giữ commit `d1dca9a`.
- **Kiểu trả về của `GetCurrentAsync`:** dùng record `EmployeeState` có thêm `Revoked`. Đề xuất Tech Lead cập nhật chữ ký trong ADR-005 nếu đồng ý.
- **T-101 finding 1** (`HubFactory` vẫn nạp `appsettings.json` của máy dev) chưa làm. Hạn chót là T-106, theo review.
