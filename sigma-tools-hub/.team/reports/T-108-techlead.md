# T-108 — techlead — CHANGES_REQUESTED

## Đã làm
- Review branch `feat/T-108-tool-access` (code `de1df59`, `d4c7cae`, `323c2d0`, cộng nit `693582a`; tip `32c0300` có thêm commit docs của PM) trong worktree `../sigma-tools-hub-techlead` (detached).
- Đọc `AccessCheck`, `ToolAccessRequest`, `ToolsController`, `ViindooController`, `Index.cshtml`, `tools.js`, test mới. Không sửa code.
- **Không chạy app**, nên không đụng Viindoo (D28 cho phép đọc nhưng review này không cần). Test dùng `ViindooStub`; `HubFactory` ghi đè `Viindoo:*` rỗng. File `appsettings.json` trong worktree không có giá trị Viindoo.

## Kết quả kiểm tra (tự chạy tại `32c0300`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | 0 Warning(s), 0 Error(s) |
| `dotnet test` | Passed 294, Failed 0 |
| `dotnet format --verify-no-changes` | exit 0 |

## Đối chiếu yêu cầu
- **ADR-003 / D10:** đúng. Phòng ban so đúng id, không kế thừa. Quyền = công khai ∪ phòng ban ∪ mã, mỗi tool một lần (test AC-27..30).
- **D11:** `AccessCheck.IsOrphan/Mark/CountOrphans` là hàm thuần, mỗi loại dùng directory riêng, Viindoo lỗi thì `null` (không đánh dấu sai), không xoá tự động. Đạt.
- **D14:** ghi chú có ở danh sách và trong modal (test AC-44). Đạt.
- **Lưu trong 1 transaction:** `SaveAccess` gọi `RemoveRange` + `Add` + sửa `IsPublic/UpdatedAt/UpdatedBy` rồi **một** `SaveChangesAsync` (ToolsController.cs ~dòng 148-162), EF bọc trong 1 transaction. Lỗi validate xảy ra trước khi chạm DB. Đạt.
- **Validate mã NV:** server dùng `EmployeeAuth.NormalizeCode`, mã **mới** phải có trong `EmployeeDirectory` (active), phòng ban mới phải có trên Viindoo, Viindoo lỗi thì từ chối mục mới nhưng vẫn gỡ/giữ được mục cũ (Q9, AC-42/43). Client kiểm trước (`^\d{4}$` + tra `employees/{code}`) nhưng server kiểm lại. Body sai kiểu và antiforgery đều có test. Đạt.
- **Select2:** thư viện có sẵn trong Vuexy, có nạp css/js, `dropdownParent` là modal (tránh lỗi focus/z-index), tuỳ chọn tạo bằng `new Option` (an toàn XSS), phòng ban đã lưu nhưng Viindoo không còn vẫn hiện và gỡ được. Đạt (chưa kiểm bằng trình duyệt, nhờ QA).
- **Nhận diện NV chỉ ở `EmployeeAuth`:** grep không thấy `SignInAsync`, `EmployeeCredentials`, cookie `HubEmployee` hay logic mã→NV nào ngoài `Portal/EmployeeAuth.cs`. `ToolsController` và `ViindooController` chỉ **tra** directory để validate mã admin nhập, không nhận diện người dùng hiện tại, và dùng lại `EmployeeAuth.NormalizeCode`. Đạt, không vi phạm ADR-005.
- **Bảo mật:** `[Authorize]` trên 2 controller (có test 401), POST có `[ValidateAntiForgeryToken]`, danh sách mã dựng bằng `textContent`, giới hạn 500 quyền.

## Quyết định cho câu hỏi của dev: công tắc "Công khai" ở 2 modal
**Chỉ giữ ở modal Phân quyền, bỏ khỏi modal sửa tool.**
- Lý do: hai nơi cùng ghi một cột. Modal sửa tool nạp `isPublic` lúc mở rồi gửi lại khi lưu, nên nếu giữa chừng admin khác đổi quyền bằng modal Phân quyền thì lưu modal sửa tool sẽ **âm thầm đặt lại** cờ công khai. `overview.md` mục 6 cũng đặt công tắc ở màn phân quyền.
- Cách làm: bỏ ô `tl-public` khỏi modal sửa tool và `isPublic` khỏi `ToolRequest`/`Values`; `Apply` không đụng `IsPublic` (tạo mới mặc định false, badge "Chưa gán cho ai" sẽ nhắc admin vào Phân quyền); cập nhật test T-107 liên quan.

## Findings
| # | Mức | Vị trí | Nội dung | Cách sửa |
|---|---|---|---|---|
| 1 | **major** | `Features/Tools/Index.cshtml:98`, `ToolRequests.cs:16,62`, `ToolsController.cs:177`, `tools.js:135,168` | Công tắc Công khai ở 2 modal gây ghi đè cờ do dữ liệu cũ (xem quyết định trên) | Bỏ khỏi modal sửa tool và khỏi `ToolRequest`; sửa test |
| 2 | minor | `ToolsController.cs` `SaveAccess` | Hai admin lưu cùng lúc có thể cùng thêm một quyền mới, vi phạm unique `(ToolId, Kind, Value)` và `SaveChangesAsync` ném `DbUpdateException` → 500 | Bắt `DbUpdateException` trả `{ success:false, error:"Phân quyền vừa được người khác thay đổi, tải lại và thử lại." }` |
| 3 | nit | `ToolAccessAdminTests.cs` | Chưa có test chứng minh "lỗi thì không đổi gì" ở mức DB sau khi lưu thất bại giữa chừng (chỉ có trường hợp validate fail) | Tuỳ chọn: thêm test lưu 2 mục có mục sai, assert DB và `IsPublic` giữ nguyên (đã có một phần ở AC-32) |
| 4 | nit | `ToolsController.cs` `GetAll` | Mỗi lần tải danh sách đều gọi 2 directory; lần đầu mà Viindoo treo có thể chờ tới ~10 giây (dev đã nêu) | Chấp nhận (cache 1 giờ, lỗi cache 1 phút). Không cần sửa |

## Câu hỏi / rủi ro / việc còn lại
- Sự cố dev đọc Viindoo thật trước D28: nay đã được D28 cho phép chỉ đọc, không có dữ liệu cá nhân trong report của dev. PM quyết việc xử lý `appsettings.json` ở repo chính; đề xuất quy trình "kiểm mục Viindoo trước khi chạy app" của dev hợp lý.
- Sau khi sửa #1 (và #2 nếu làm), tôi chỉ cần re-review diff nhỏ. QA nên đợi bản sửa rồi mới test modal sửa tool, và kiểm tay Select2 bằng trình duyệt (chưa ai kiểm).
- `stash@{0}` có từ trước vẫn chờ PM quyết.

STATUS: CHANGES_REQUESTED T-108

---
# Re-review (vòng sửa, theo mục "Vòng sửa" của T-108-dev.md) — DONE
Xem hai commit `5d9dff6`, `3c78492` (đã rebase, nằm dưới `feat/T-113-portal-i18n`). Kiểm trên worktree tại tip T-113: build `-warnaserror` 0 Warning/0 Error, `dotnet test` 338 pass / 0 fail, `dotnet format --verify-no-changes` exit 0.

| Finding | Kết quả |
|---|---|
| #1 major (công tắc Công khai 2 modal) | **Đã sửa đúng.** `IsPublic` bị bỏ khỏi `ToolRequest` và `Values`, `Apply` không đụng cờ này, tool mới mặc định không công khai, cờ chỉ đổi qua `POST api/{id}/access`. Test `Tool_form_cannot_change_the_public_flag` kiểm đúng kịch bản ghi đè dữ liệu cũ. |
| #2 minor (đụng unique index) | **Đã sửa.** `SaveAccess` bắt `DbUpdateException`, trả `{ success:false, error }` (nay là key `Access.Err.Concurrent`), không lưu gì. Có `ToolAccessConcurrencyTests` dùng `SaveChangesInterceptor` giả lập. |
| #3, #4 nit | Giữ nguyên, chấp nhận. |

Không có finding mới. **Approve T-108.**

STATUS: DONE T-108
