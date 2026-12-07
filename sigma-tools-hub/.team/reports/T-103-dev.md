# T-103 — dev — DONE

## Đã làm
- Branch `feat/T-103-viindoo`, tách từ `feat/T-102-data-model`. Có 2 commit, chưa push:
  - `4279a71 feat: add read-only Viindoo client with employee and department directories`
  - `c151312 test: add ViindooStub and Viindoo directory tests`
- **Không gọi Viindoo thật.** Mọi test đều đi qua `ViindooStub`. Không có dữ liệu cá nhân thật nào trong repo.
- `Features/Viindoo/ViindooRpc.cs`: rút gọn từ toast.
  - Chỉ giữ đăng nhập, `PostAsync`, `SearchReadAsync`, `ReadAsync`, `Str`. Thêm 2 helper nhỏ `Int` và `Many2One` để đọc `department_id`.
  - Whitelist `AllowedMethods` = `search_read`, `read`, `fields_get`. Gọi method ngoài danh sách này thì throw. Không có hàm ghi nào.
  - `search_read` có `limit <= 0` thì throw trước khi gửi request. `read` nhận tối đa 500 id.
  - Thiếu cấu hình thì throw "Chưa cấu hình kết nối Viindoo". Hết phiên thì đăng nhập lại và thử lại 1 lần (giống toast).
- `Features/Viindoo/EmployeeDirectory.cs`:
  - Record `ViindooEmployee(Code, Name, DepartmentId?, DepartmentName?)`.
  - Đọc `hr.employee.category` (`id`, `name`) và `hr.employee` (`id`, `name`, `category_ids`, `department_id`, `__last_update`), limit 5000.
  - `TagToCode`: bỏ mọi khoảng trắng, viết hoa, chỉ nhận `SVN` + 4 chữ số (quy tắc toast, D15).
  - `Build`: mã trùng thì lấy bản ghi có `__last_update` mới nhất; bằng nhau thì lấy id nhỏ nhất (AC-12). `department_id = false` thì phòng ban là null.
  - Hàm `FindAsync(code)` trả về `(Employee?, Available)`.
- `Features/Viindoo/DepartmentDirectory.cs`: đọc `hr.department` (`id`, `complete_name`) limit 1000, key theo id.
- `Features/Viindoo/DirectoryResult.cs`: `DirectoryResult<TKey, TItem>(Available, Items)` theo overview §8.
  Viindoo lỗi thì trả `Available = false`. Đọc được nhưng không có dữ liệu thì trả `Available = true` với `Items` rỗng.
- `Features/Viindoo/CachedDirectory.cs`: helper nhỏ dùng chung cho 2 directory.
  - Đọc thành công thì cache 1 giờ. Đọc lỗi thì ghi log warning và cache kết quả "unavailable" 1 phút.
  - Có `SemaphoreSlim` để nhiều request đồng thời chỉ đọc Viindoo 1 lần.
  - File này không có trong danh sách file của overview. Tôi tách ra để 2 directory không lặp code cache.
- `Program.cs` đăng ký (giống toast):
  - `ViindooRpcOptions` (section `Viindoo`).
  - Named HttpClient `viindoo-rpc`: giữ cookie, timeout 30 giây, không xoay vòng handler.
  - `ViindooRpc`, `EmployeeDirectory` và `DepartmentDirectory` là singleton, kèm `AddMemoryCache`.
- `tests/SigmaHub.Tests/ViindooStub.cs`:
  - Viindoo giả với dữ liệu trong bộ nhớ: `Tag(...)`, `Employee(...)`, `Department(...)`.
  - Ghi lại mọi lời gọi (`Calls`) và mọi vi phạm (`Violations`: method ngoài whitelist, `search_read` thiếu limit). Test kiểm bằng `AssertReadOnly()`.
    Stub ghi vi phạm lại chứ không throw, vì directory nuốt exception thành "unavailable" nên throw sẽ bị che mất.
  - Chế độ lỗi: `Failing` (HTTP 500), `ExpireSessions` (giả lập hết phiên), `RejectLogin`.
  - `Use(factory)` cắm stub vào app test. `CreateRpc()` tạo `ViindooRpc` riêng để unit test.

## File thay đổi
- `src/SigmaHub.Web/Features/Viindoo/`: `ViindooRpc.cs`, `EmployeeDirectory.cs`, `DepartmentDirectory.cs`, `DirectoryResult.cs`, `CachedDirectory.cs` (mới)
- `src/SigmaHub.Web/Program.cs` (đăng ký Viindoo)
- `tests/SigmaHub.Tests/`: `ViindooStub.cs`, `ViindooRpcTests.cs`, `EmployeeDirectoryTests.cs` (mới)

Không thêm dependency. `IMemoryCache` và `IHttpClientFactory` có sẵn trong shared framework ASP.NET Core.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`: `Passed! - Failed: 0, Passed: 89, Skipped: 0, Total: 89`. Trong đó 33 test mới của T-103.
- `dotnet format --verify-no-changes`: exit 0
- Test chính:
  - Whitelist đúng 3 method, và public API của `ViindooRpc` không có tên method nào kiểu ghi.
  - Gọi `search_read` với limit 0 hoặc -1 thì throw và không có request nào được gửi. `read` hơn 500 id thì throw.
  - Thiếu cấu hình thì throw, không gửi request. Chỉ đăng nhập 1 lần. Hết phiên thì đăng nhập lại 1 lần. Sai đăng nhập hoặc HTTP 500 thì throw.
  - `TagToCode` với 12 trường hợp: có khoảng trắng hoặc tab, chữ thường, `061`, `SVN 00892`, thiếu số, có chữ, `HR Staff`, rỗng, null.
  - `Build`: lấy được phòng ban; phòng ban null; NV không có thẻ hoặc thẻ sai thì bị bỏ; mã trùng lấy bản ghi mới nhất, bằng nhau lấy id nhỏ nhất (AC-12).
  - Limit gửi đi: 5000 cho `hr.employee` và `hr.employee.category`, 1000 cho `hr.department`.
  - Viindoo lỗi thì `Available = false` (không phải danh sách rỗng). Trong 1 phút không gọi lại; sau 1 phút thì đọc lại được.
  - Đọc rỗng thì `Available = true`. Cache giữ đúng 1 giờ, test bằng clock giả của `MemoryCache`. 20 request đồng thời chỉ đọc 1 lần.
  - Phòng ban lỗi thì unavailable.
  - Integration: app chưa cấu hình Viindoo, hoặc Viindoo lỗi, thì directory báo unavailable và `GET /` vẫn trả 200.
  - Integration: app đọc được NV qua stub.

## Hướng dẫn QA
- `dotnet test --filter "FullyQualifiedName~Viindoo|FullyQualifiedName~EmployeeDirectory"`.
- Chạy app với `appsettings.json` dev có mục Viindoo để trống: app khởi động bình thường, `/` vẫn 200.
- Không được trỏ app dev tới Viindoo thật nếu chưa có user cho phép qua PM.

## Câu hỏi / rủi ro / việc còn lại
- Số liệu thật ở T-003 (khoảng 162 NV active, 230 thẻ, 36 phòng ban) thấp hơn nhiều so với limit 5000/1000, nên không cần phân trang.
- Tên phòng ban của NV lấy từ tên hiển thị trong `department_id` của `hr.employee`. Tên trong `DepartmentDirectory` lấy từ `complete_name`. Hai tên này có thể khác nhau một chút. Màn admin (T-108) nên dùng `DepartmentDirectory`.
- `ViindooController` (API tra cứu cho admin) chưa làm. Theo overview, nó thuộc màn admin (T-107/T-108).
- File mới ngoài danh sách của overview: `CachedDirectory.cs` và `DirectoryResult.cs`. Nếu Tech Lead muốn, có thể gộp vào file directory.
