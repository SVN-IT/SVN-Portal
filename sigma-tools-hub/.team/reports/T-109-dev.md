# T-109 — dev — DONE

## Đã làm
Branch `feat/T-109-admin-mgmt`, tách từ `feat/T-113-portal-i18n`. Có 2 commit, chưa push:
- `8a85d00 feat: add admin management with add, reset password and delete`
- `14985a2 docs: add T-109 screenshots (demo data only)`

Commit chỉ `git add` đúng file code và ảnh chụp. Không đụng `.team/` và `docs/architecture/`; hai file trong đó đang có thay đổi chưa commit, là của Tech Lead.

### Logic: `Features/Admins/AdminList.cs`, `AdminRequests.cs`
- `AdminList.Build(superCodes, dbAdmins, employees, currentCode)` là hàm thuần.
  - **Super admin trong config xếp trước**, chỉ xem: không có nút xoá, không có nút đặt lại mật khẩu (AC-36, AC-38), không bị đánh dấu theo Viindoo (AC-48).
  - **Mã vừa có trong config vừa có trong DB thì chỉ hiện 1 dòng super admin** (AC-39, REQ Q12). Bản ghi DB đó không thao tác được qua giao diện.
  - **Dòng của chính mình** có nhãn "Bạn", không xoá được (AC-35) và không đặt lại mật khẩu ở đây (dùng trang Đổi mật khẩu).
  - **Admin DB không còn trên Viindoo** có `orphan = true` (D11, AC-40). Viindoo không đọc được thì `orphan = null`, không đánh dấu (AC-43).
  - Tên lấy từ Viindoo nếu còn, nếu không thì dùng tên lưu lúc thêm.
- `AddAdminRequest.Validate()` chỉ kiểm định dạng:
  - Mã chuẩn hoá về `SVN####`, chấp nhận nhập `0910` hay `svn 0910`.
  - Mật khẩu ≥ `AdminAuth.MinPasswordLength` (8).
  - Lỗi trả về dạng `UserMessage` (key + tham số), để dịch theo ngôn ngữ.

### API: `AdminsController` (`/admin/admins`, `[Authorize]`)
- `GET ""`: trang quản lý. `GET api`: danh sách kèm `viindooAvailable`.
- `POST api` (thêm admin, AC-33). **Admin nào cũng thêm được** (D12). Thứ tự kiểm:
  1. Định dạng mã và mật khẩu.
  2. Không phải super admin.
  3. Chưa là admin.
  4. **Mã phải đang active trên Viindoo** (REQ quy tắc 8). Viindoo lỗi thì từ chối, vì không kiểm được.
  
  Lưu tên NV lấy từ Viindoo; băm mật khẩu bằng `AdminAuth.SetPassword` (PBKDF2, có stamp); `CreatedBy` là mã admin đang thao tác.
  Nếu hai admin thêm cùng một mã cùng lúc thì bắt `DbUpdateException` và báo "đã là admin".
- `POST api/{id}/delete`:
  - Không xoá chính mình (AC-35), không xoá mã nằm trong config (AC-36).
  - **Phiên đang mở của người bị xoá bị đá ở request kế tiếp** (AC-34), nhờ `IsStillValidAsync` có từ T-106.
- `POST api/{id}/password` (đặt lại mật khẩu cho admin DB khác):
  - Mật khẩu ≥ 8 ký tự. `SetPassword` đổi stamp, nên các phiên cũ của người đó bị đăng xuất.
  - Không áp dụng cho chính mình hoặc super admin.
- Mọi POST có antiforgery. Body sai kiểu thì trả "Dữ liệu gửi lên không hợp lệ.". Id không tồn tại thì trả thông báo lỗi.

### Giao diện: `Features/Admins/Index.cshtml` + `wwwroot/js/admins/admins.js`
- Dùng lại kiểu của T-115 và T-107:
  - Card, bảng; nút trong cột chức năng dạng `btn-sm btn-icon btn-label-*` có tooltip và `aria-label`: Đặt lại mật khẩu (cam), Xoá (đỏ).
  - Xoá phải xác nhận qua `HubConfirm.danger` (SweetAlert2).
  - Thông báo kết quả bằng notyf.
- **Bảng:** Mã NV, Tên, Loại, Ngày thêm.
  - Cột Loại có nhãn "Super admin (config)" hoặc "Admin", "Bạn", và nhãn đỏ "Không còn trên Viindoo".
  - Cột Ngày thêm có ngày và người thêm.
- Ghi chú cố định ở đầu trang (D12). Có cảnh báo khi Viindoo không đọc được.
- **Modal Thêm admin:**
  - Ô `SVN` + 4 số. Gõ đủ 4 số thì **tra Viindoo ngay** và hiện tên (xanh) hoặc lỗi (đỏ).
  - Mật khẩu khởi tạo và ô nhập lại. Kiểm ở trình duyệt trước, server kiểm lại.
- **Modal Đặt lại mật khẩu:** ghi rõ đang đặt cho ai và nhắc "các phiên đang mở sẽ bị đăng xuất".
- **i18n (T-113):** thêm 33 key vi/en (`Admins.*`, `Js.Admins.*`), tổng cộng 200 key. Không còn chuỗi viết cứng trong view hay JS.

## File thay đổi
- `src/SigmaHub.Web/Features/Admins/`: `AdminList.cs`, `AdminRequests.cs`, `AdminsController.cs`, `Index.cshtml` (mới)
- `src/SigmaHub.Web/wwwroot/js/admins/admins.js` (mới)
- `src/SigmaHub.Web/Shared/Resources/SharedResource.resx`, `SharedResource.en.resx`
- `tests/SigmaHub.Tests/AdminListTests.cs`, `AdminsAdminTests.cs` (mới)
- `docs/qa/screenshots/T-109/*.png` (5 ảnh)

Không thêm dependency.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`, chạy 2 lần: `Passed! - Failed: 0, Passed: 364, Skipped: 0, Total: 364`. Có 26 test mới so với 338.
  - Lần đầu fail 1 test do **dữ liệu test sai**: mã SVN0100 đã được seed sẵn làm admin, nên app trả "đã là admin" — trả lời đúng. Đã đổi test sang mã SVN0199.
- `dotnet format --verify-no-changes`: exit 0
- `node --check wwwroot/js/admins/admins.js`: OK
- Test `LocalizationTests` (từ T-113) pass, nên mọi key mới đều có đủ vi và en và đều tồn tại.
- **Test mới:**
  - **Unit (`AdminListTests`):** thứ tự super admin rồi admin DB; super admin chỉ xem; dòng của chính mình; mã trùng config và DB chỉ ra 1 dòng; đánh dấu `true`/`false`/`null`; tên lấy từ Viindoo hoặc tên đã lưu; 5 trường hợp định dạng mã và mật khẩu.
  - **Integration (`AdminsAdminTests`, stub Viindoo):**
    - **AC-33:** admin DB (không phải super) thêm được NV đang active. Bản ghi có tên lấy từ Viindoo, có `CreatedBy`, hash dạng `AQAAAA…` không chứa mật khẩu gốc. Người mới đăng nhập được.
    - **Thêm bị từ chối với đúng thông báo:** mã không có trên Viindoo, mã đã là admin, mã của super admin, mã sai dạng, mật khẩu ngắn. Không có bản ghi nào được tạo.
    - **AC-34:** xoá admin thì phiên đang mở của người đó bị đá ở request kế tiếp, và không đăng nhập lại được.
    - **AC-35:** không tự xoá được; danh sách trả `canDelete = false` cho dòng của mình.
    - **AC-36, AC-39:** mã vừa có trong config vừa có trong DB chỉ ra 1 dòng super. Gọi thẳng API xoá hay đặt lại mật khẩu cho bản ghi DB của mã đó đều bị từ chối; mật khẩu config vẫn dùng được.
    - **D11, AC-43:** admin DB đã nghỉ có `orphan = true`. Viindoo lỗi thì `orphan = null`, `viindooAvailable = false`, và không thêm được admin.
    - **Đặt lại mật khẩu:** mật khẩu ngắn bị từ chối. Đặt thành công thì phiên cũ bị đá, mật khẩu cũ hết dùng được, mật khẩu mới dùng được. Không tự đặt lại cho mình ở đây.
    - **Bảo mật:** chưa đăng nhập thì API trả 401, trang chuyển sang login. POST thiếu antiforgery thì 400. JSON hỏng thì trả lỗi rõ ràng.
    - **EN:** trang và thông báo lỗi ra tiếng Anh.
- **Chụp màn hình** bằng headless Chrome:
  - App chạy với DB SQLite riêng trong scratchpad và **Viindoo giả ở localhost** (NV demo do tôi đặt), nên **không có dữ liệu thật** (D28).
  - Luồng đã chạy thật trên trình duyệt: thêm 2 admin (tra tên hoạt động), mở hộp xác nhận xoá rồi Huỷ, mở modal đặt lại mật khẩu, chuyển sang EN.
  - 5 ảnh trong `docs/qa/screenshots/T-109/`: `admins-list-pc-vi`, `admins-add-modal-pc-vi`, `admins-delete-confirm-pc-vi`, `admins-reset-modal-pc-vi`, `admins-list-pc-en`.

## Hướng dẫn QA
```fish
cd ~/work/sigma-tools-hub; git checkout feat/T-109-admin-mgmt
dotnet test --filter "FullyQualifiedName~Admin"
cd src/SigmaHub.Web; dotnet run --launch-profile http    # /admin/admins (super admin truyền qua env tạm)
```
- Thêm admin bằng một mã đang active: gõ đủ 4 số thì thấy tên. Mã không có trên Viindoo thì báo đỏ, bấm Thêm thì server từ chối.
- Đăng nhập bằng admin vừa thêm ở một trình duyệt khác. Dùng super admin xoá admin đó, rồi F5 ở trình duyệt kia: phải bị đá về trang login.
- Dòng của chính mình và dòng super admin không có nút xoá.
- Chuyển EN: mọi chữ trên trang, modal và hộp xác nhận đều ra tiếng Anh.
- Lưu ý D28: Viindoo thật chỉ được đọc; không ghi tên hay mã NV thật vào report.

## Câu hỏi / rủi ro / việc còn lại
- **Đặt lại mật khẩu cho admin khác:** ADR-004 có nhắc ("có nút đặt lại mật khẩu") nhưng REQ không có AC riêng. Tôi làm theo ADR.
- **Admin DB nghỉ việc mà vẫn đang có phiên** sẽ bị đá ở request kế tiếp (đã làm ở vòng sửa T-106). Màn này chỉ đánh dấu để admin khác dọn, không tự xoá (D11).
- **Bản ghi DB bị super admin che** (cùng mã với config) không xoá được qua giao diện (REQ Q12). Muốn bỏ thì xoá trực tiếp trong DB.
- **Nút đóng (X) của modal nhỏ** nằm lệch ra ngoài góc trên phải. Đây là kiểu mặc định của Vuexy cho modal không cuộn; modal Tool (có cuộn) thì nút nằm trong. Muốn thống nhất thì cần thêm 1 dòng CSS.
