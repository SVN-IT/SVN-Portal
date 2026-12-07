# ADR-005: Gom xác thực NV về một class `EmployeeAuth` để sau này thêm mật khẩu NV chỉ sửa 1 chỗ và thêm 1 bảng

- Trạng thái: Đã duyệt (GATE 2, 2026-11-28)
- Ngày: 28/11/2026 (theo D5)

## Context
D5: v1 chỉ nhập mã NV. Sau này có thể thêm mật khẩu cho NV, và việc đó phải không ảnh hưởng nhiều tới phần còn lại. Không được over-engineer.

## Decision
Có **một** class `sealed EmployeeAuth` trong `Features/Portal/`, đăng ký scoped. Đây là nơi **duy nhất** biết "NV được nhận diện như thế nào".
```csharp
public sealed record EmployeeCredentials(string Code);   // future: add Password
public enum EmployeeSignInStatus { Ok, InvalidFormat, NotFound, ViindooUnavailable, Throttled }   // future: WrongPassword
public sealed record CurrentEmployee(string Code, string Name, int? DepartmentId, string? DepartmentName);

public sealed class EmployeeAuth(EmployeeDirectory directory, LoginThrottle throttle, IHttpContextAccessor http)
{
    public static string? NormalizeCode(string? input);                       // "0902" | "svn 0902" -> "SVN0902"
    public Task<EmployeeSignInStatus> SignInAsync(EmployeeCredentials input);  // verify + issue HubEmployee cookie
    public Task SignOutAsync();
    public Task<EmployeeState> GetCurrentAsync();   // used by GET / every request
    public Task<bool> TouchAsync();                 // POST /touch: slide the session
}
// T-104: Revoked = code no longer active on Viindoo (D11), cookie already removed
public sealed record EmployeeState(CurrentEmployee? Employee, bool ViindooAvailable, bool Revoked);
```
Quy tắc ràng buộc (Tech Lead kiểm khi review):
- `PortalController` và view chỉ gọi `EmployeeAuth`. Không nơi nào khác đọc claim của `HubEmployee`, gọi `SignInAsync` với scheme này, hay gọi `EmployeeDirectory` để nhận diện NV.
- `ToolVisibility` chỉ nhận `CurrentEmployee?` và không biết NV được xác thực ra sao.
- Cấu hình cookie (10 phút, 12 giờ, `OnValidatePrincipal`) đặt trong `EmployeeAuth.ConfigureCookie(CookieAuthenticationOptions)` để Program.cs gọi. Mọi thứ về phiên NV nằm chung 1 file.
- **Không** tạo interface `IEmployeeAuth`: chỉ có 1 cài đặt, và test dùng `ViindooStub` qua HTTP nên không cần mock. Khi nào có cài đặt thứ hai thật thì mới tách interface.

**Khi thêm mật khẩu NV (để tham khảo, không làm ở v1):**
1. Thêm bảng `Hub_EmployeeCredential(EmployeeCode PK, PasswordHash, PasswordChangedAt)` và 1 migration.
2. `EmployeeCredentials` thêm `Password`. `SignInAsync` thêm bước so hash bằng `PasswordHasher` và trạng thái `WrongPassword`. Claim thêm `stamp`, `OnValidatePrincipal` kiểm stamp, giống admin.
3. Form ở `Index.cshtml` thêm ô mật khẩu.

Ngoài 3 điểm trên thì không phải sửa gì: cookie, `ToolVisibility`, phân quyền và màn admin giữ nguyên.
Các luồng kèm theo như đặt mật khẩu lần đầu hay quên mật khẩu là tính năng mới, sẽ có REQ riêng. ADR này không hứa những luồng đó cũng chỉ cần sửa 1 chỗ.

## Alternatives
- Interface cộng strategy hoặc provider (`IEmployeeAuthenticator`, `CodeOnlyAuthenticator`, `PasswordAuthenticator`): linh hoạt hơn nhưng là trừu tượng hoá trước khi có nhu cầu. Đúng kiểu over-engineer toast đã bỏ.
- Dùng ASP.NET Identity cho NV ngay từ đầu: nặng, và v1 chưa cần.
- Để logic trong controller: lúc thêm mật khẩu sẽ phải sửa rải rác ở controller, view, cookie config. Đây chính là điều D5 muốn tránh.

## Consequences
- Một file hơi dài (khoảng 150 dòng) nhưng dễ tìm. Test tập trung vào `EmployeeAuth` qua `HubFactory`, và `NormalizeCode` có unit test riêng.
- Thêm mật khẩu NV sau này cần 1 bảng, 1 migration, sửa `EmployeeAuth` và form. Không phải đụng phân quyền hay admin.
