# ADR-004: Admin: mã NV + mật khẩu; super admin trong appsettings.json, admin khác lưu hash trong DB

- Trạng thái: Đã duyệt (GATE 2, 2026-11-28)
- Ngày: 28/11/2026 (v1.1 theo D3, D11, D12)

## Context
D3: super admin khai mã NV và mật khẩu trong `appsettings.json` (gitignore, publish theo app theo D17, xem ADR-001). Admin khác lưu hash trong DB.
D12: mọi admin được thêm và xoá admin. Không ai xoá được chính mình. Super admin không xoá được qua giao diện.
REQ: AC-18 (thông báo chung), AC-19 (khoá tạm), AC-34 (xoá thì phiên bị vô hiệu), AC-38 (không có luồng đặt mật khẩu lần đầu), AC-39 (config ưu tiên), G5 (admin nghỉ việc).

## Decision
- `Hub_Admin(EmployeeCode unique, Name, PasswordHash, PasswordChangedAt, ...)`, băm bằng `PasswordHasher<HubAdmin>` (PBKDF2, có salt).
- `Hub:SuperAdmins[] { EmployeeCode, Password }` đọc bằng `IOptionsMonitor`, nên sửa file trên server là có hiệu lực, không cần restart.
  So mật khẩu bằng `CryptographicOperations.FixedTimeEquals`. Mật khẩu rỗng thì không đăng nhập được.
- Toàn bộ logic nằm trong `AdminAuth` (`Features/Account`). Thứ tự xử lý:
  1. Throttle.
  2. Nếu là super admin thì chỉ so với config (AC-39).
  3. Nếu không, so với `Hub_Admin`.
  4. Admin DB: nếu `EmployeeDirectory.Available` và mã không còn active thì từ chối (G5). Viindoo lỗi thì bỏ qua bước này, vì đã có mật khẩu là yếu tố xác thực thật.
- Sai thì ghi nhận vào `LoginThrottle` theo key `(IP, mã)`: **5 lần sai trong cửa sổ 15 phút** thì khoá 5 phút (AC-19, D18). Thông báo luôn là "Sai mã hoặc mật khẩu". Khi bị khoá thì báo "Thử lại sau ít phút".
  - *Quyết định T-106 (a):* cửa sổ đếm là 15 phút. Nếu cửa sổ chỉ 5 phút, kẻ dò có thể thử 4 lần mỗi 5 phút mà không bao giờ bị khoá (khoảng 1.150 lần/ngày/IP/mã). Với 15 phút thì tối đa khoảng 4 lần mỗi 15 phút.
  - Nhập sai mật khẩu hiện tại ở màn Đổi mật khẩu cũng bị đếm vào cùng key `(IP, mã)` này, để phiên bị chiếm không dò được mật khẩu.
- Cookie `HubAdmin`: claim code, name, `is_super`, `stamp`. 8 giờ sliding, cookie phiên (không persistent).
  - Stamp của admin DB là `PasswordChangedAt.Ticks`.
  - Stamp của super admin là **SHA-256 (hex, 16 ký tự đầu) của mật khẩu trong config** (sửa ở T-106, thay cho stamp rỗng). Đổi mật khẩu super admin trong config thì mọi phiên cũ của super admin đó bị đá. Stamp nằm trong cookie đã mã hoá bằng Data Protection, nên không lộ ra client.
  - `OnValidatePrincipal` kiểm admin còn tồn tại (trong config hoặc DB) và stamp khớp. Không khớp thì đăng xuất ngay ở request kế tiếp (AC-34). Đổi mật khẩu cũng làm các phiên khác bị đá.
  - *Quyết định T-106 (b):* với admin DB, `OnValidatePrincipal` kiểm thêm **mã còn active trên Viindoo ở mỗi request**. Việc kiểm chỉ đọc cache `EmployeeDirectory` (1 giờ), không gọi Viindoo thêm. Viindoo không đọc được thì cho qua (fail-open như AC-47). Super admin không bị kiểm.
    Lý do: cookie admin trượt 8 giờ không có trần, nên admin đã nghỉ việc mà vẫn dùng thì phiên sống mãi. D11 yêu cầu chỉ NV active mới hợp lệ. Hệ quả: admin nghỉ việc bị đá trong tối đa khoảng 1 giờ, tức thời hạn của cache.
- Quản lý admin (D12): thêm (mã active trên Viindoo, không trùng, không phải super admin, mật khẩu ≥ 8), xoá (chặn xoá chính mình, chặn xoá super admin), đặt lại mật khẩu.
  Danh sách gộp super admin (nhãn "Super admin (config)", chỉ xem) với admin DB. Mã trùng thì hiện 1 dòng.
  Admin DB có mã không còn trên Viindoo được đánh dấu (D11).
- Admin DB tự đổi mật khẩu (phải nhập mật khẩu cũ). Super admin không có chức năng này trên giao diện (AC-38).

## Alternatives
- ASP.NET Core Identity: thêm khoảng 7 bảng, quá nặng.
- Lưu hash mật khẩu super admin trong config: an toàn hơn nếu lộ file, nhưng trái D3 (user muốn khai mật khẩu). File chỉ có trên server.
- Throttle chỉ theo IP: cả xưởng chung NAT sẽ khoá lẫn nhau. Khoá theo (IP, mã) đúng với NFR của REQ.

## Consequences
- Mật khẩu super admin nằm dạng chữ thường trong file `appsettings.json` trên server, giống cách toast đang làm. Cần giới hạn quyền đọc file đó trên server.
- Throttle nằm trong RAM: restart app thì bộ đếm về 0, và không dùng chung giữa nhiều instance. Chấp nhận, vì chỉ có 1 instance IIS.
- Nhiều admin ngang quyền có thể xoá lẫn nhau. Super admin luôn còn để khôi phục.
