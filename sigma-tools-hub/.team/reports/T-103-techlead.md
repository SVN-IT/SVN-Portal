# T-103 — techlead — DONE (approve)

## Đã làm
- Review 2 commit `4279a71` và `c151312` (sau T-102) trên worktree riêng `../sigma-tools-hub-techlead`, checkout ở chế độ detached tại `c151312`. Không đụng repo chính.
- Đọc `ViindooRpc`, `EmployeeDirectory`, `DepartmentDirectory`, `CachedDirectory`, `DirectoryResult`, phần sửa trong `Program.cs`, `ViindooStub`, `ViindooRpcTests`, `EmployeeDirectoryTests`.
  Đối chiếu với overview §8, ADR-002, D11, D15 và dữ kiện ở T-003.
- Việc thêm theo yêu cầu của PM: cập nhật ADR-002 (và 1 dòng trong overview §5) cho PM-2, chi tiết ở mục cuối.
- Không sửa code.

## Kết quả kiểm tra (tự chạy trong worktree, tại `c151312`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test` | `Passed! - Failed: 0, Passed: 89, Skipped: 0, Total: 89` |
| `dotnet format --verify-no-changes` | exit 0 |
| `git grep` secret và URL thật trong `6cca5b9..HEAD` | Không có secret. URL trong code và test chỉ là `viindoo.test`, `example.test`, `localhost` |

## Kiểm tra đặc biệt
- **Không có đường ghi:**
  - `CallKwAsync` (`ViindooRpc.cs:56-59`) là đường duy nhất tới `call_kw`. Nó kiểm `AllowedMethods = {search_read, read, fields_get}` trước khi gửi.
  - Public API chỉ có `SearchReadAsync` và `ReadAsync` (cộng helper `Str`, `Int`, `Many2One`). Không có `WriteMethods` hay hàm nào giống `ViindooRpc.Production.cs` của toast.
  - Có test khoá cả whitelist (`ViindooRpcTests.cs:10-13`, so đúng 3 phần tử) lẫn tên method public. Sau này ai thêm method ghi vào whitelist thì test fail.
- **Mọi search_read có limit:**
  - `SearchReadAsync` throw khi `limit <= 0`, trước khi gửi request (có test).
  - 3 lời gọi thật dùng limit 5000, 5000 và 1000 (`EmployeeDirectory.cs:32-34`, `DepartmentDirectory.cs:22`).
  - Stub ghi lại vi phạm, và test gọi `AssertReadOnly()`.
- **Quy tắc mã (D15, AC-12):**
  - `TagToCode` bỏ mọi khoảng trắng, viết hoa, chỉ nhận `SVN` + 4 số.
  - Mã trùng: so `__last_update` theo thứ tự chuỗi (đúng với định dạng của Odoo), bằng nhau thì lấy id nhỏ nhất. Giống toast, có test.
- **D2:** phân biệt "Viindoo lỗi" (`Available=false`) với "đọc được nhưng rỗng" (`Available=true`). Lỗi được cache 1 phút, thành công cache 1 giờ. 20 request đồng thời chỉ đọc 1 lần. Đều có test.
- **D11:** `search_read` mặc định chỉ trả NV active. Không có gì ghi đè `active_test`.
- File `CachedDirectory.cs` và `DirectoryResult.cs` nằm ngoài danh sách của overview: **chấp nhận**. Tách ra hợp lý vì 2 directory dùng chung, không phải over-engineer.

## Findings
| # | File:line | Mức | Vấn đề | Đề xuất |
|---|---|---|---|---|
| 1 | `src/SigmaHub.Web/Program.cs` (đoạn `AddHttpClient(ViindooRpc.HttpClientName, c => c.Timeout = 30s)`) + `Features/Viindoo/CachedDirectory.cs:21-28` | minor | Khi Viindoo **treo** (không phải trả lỗi ngay), lần đọc chạy trong lúc giữ `loadLock`. Đăng nhập rồi gọi 2 `search_read` nối tiếp, mỗi lần tối đa 30 giây, nên có thể kéo tới khoảng 90 giây. Mọi request cùng lúc (`/enter`, và `GET /` có cookie từ T-104) phải chờ chừng đó. Sau 1 phút cache "unavailable" hết hạn, người tiếp theo lại chờ tiếp. REQ yêu cầu "Viindoo lỗi không làm sập trang chính" và "≤ 2 giây". Tool công khai vẫn hiện, nhưng trang sẽ treo lâu. | Giảm timeout của client `viindoo-rpc` xuống khoảng 10 giây (dữ liệu thật rất nhỏ, xem T-003). Có thể làm ở T-104 khi nối `EmployeeAuth`, kèm 1 test: stub chậm thì `GET /` trả về trong thời gian giới hạn và có cảnh báo |
| 2 | `src/SigmaHub.Web/Features/Viindoo/EmployeeDirectory.cs:32-34`, `DepartmentDirectory.cs:22` | nit | Nếu số dòng trả về đúng bằng `MaxRecords` thì dữ liệu có thể đã bị cắt mà không ai biết. | Ghi `LogWarning` khi `rows.Count == limit`. Không gấp, vì thực tế chỉ khoảng 230/5000 |
| 3 | `src/SigmaHub.Web/Features/Viindoo/CachedDirectory.cs:32` | nit | `catch (Exception)` cũng nuốt cả lỗi lập trình (ví dụ `ArgumentOutOfRangeException` khi lỡ đặt limit 0), biến thành "unavailable". Có log warning kèm exception nên vẫn truy được. | Chấp nhận. Có thể nâng lên `LogError` khi exception không phải `HttpRequestException`, `TaskCanceledException` hay `InvalidOperationException` |
| 4 | `src/SigmaHub.Web/Features/Viindoo/EmployeeDirectory.cs:78` và `DepartmentDirectory.cs:30` | nit | Tên phòng ban của NV lấy từ `department_id` (tên hiển thị), còn `DepartmentDirectory` dùng `complete_name`. Hai tên có thể khác nhau (Dev đã ghi). | T-108: màn admin hiện tên từ `DepartmentDirectory`. Trang chính chỉ cần id |

Không có finding mức blocker hay major.

## Cập nhật ADR-002 (PM-2, nhiều tab dùng chung bộ đếm rảnh)
Thêm 1 gạch đầu dòng vào mục "Timer client" của `docs/architecture/ADR-002-employee-code-entry.md`, và 1 dòng ở overview §5:
- Mốc thao tác cuối lưu ở `localStorage['hub.lastActivity']`, ghi có throttle 1 giây, đọc và ghi trong try/catch.
- Mỗi tab tính thời gian rảnh theo `max(mốc của tab, mốc trong localStorage)`.
- Tab nào phát hiện rảnh đủ 10 phút thì gọi `/leave` và ghi `hub.leftAt`. Các tab khác nghe sự kiện `storage` thì reload, không gọi `/leave` lần nữa.
- Không dùng BroadcastChannel. localStorage không dùng được thì quay về đếm theo từng tab, và cookie server 10 phút vẫn là chốt cuối.

Dev làm phần này ở T-105, QA kiểm bằng TC-13.10.

## Câu hỏi / rủi ro / việc còn lại
- Finding 1 nên đưa vào ghi chú kỹ thuật của T-104.
- Hai finding còn mở của T-101 (`HubFactory` đọc `appsettings.json` của máy dev; `/error` chỉ map GET) vẫn chưa xử lý, cần làm ở T-104/T-106.
- Worktree `../sigma-tools-hub-techlead` được giữ lại để dùng cho các lần review sau (đang detached ở `c151312`).

STATUS: DONE T-103
