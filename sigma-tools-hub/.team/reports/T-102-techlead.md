# T-102 — techlead — DONE (approve)

## Đã làm
- Review 3 commit `cc94206`, `3c23a82`, `7a09306` (sau T-101) trên worktree riêng `../sigma-tools-hub-techlead`, checkout ở chế độ detached tại `7a09306`.
  Không đụng repo chính. Tạo `appsettings.json` từ file example trong worktree.
- Đọc entity, `HubDbContext`, migration, snapshot, `db/scripts/001_Init.sql`, `DataModelTests`, `SqlScriptTests`. Đối chiếu với overview §4, conventions §7 và quy tắc script của toast.
- Không sửa code.

## Kết quả kiểm tra (tự chạy trong worktree, tại `7a09306`)
| Lệnh | Kết quả |
|---|---|
| `dotnet build --no-incremental -warnaserror` | `0 Warning(s) 0 Error(s)` |
| `dotnet test` | `Passed! - Failed: 0, Passed: 56, Skipped: 0, Total: 56` |
| `dotnet format --verify-no-changes` | exit 0 |
| `dotnet-ef migrations has-pending-model-changes` | `No changes have been made to the model since the last migration.` |
| Sinh lại `migrations script --idempotent` vào scratchpad, áp quy tắc toast (USE, đổi `[dbo].[` thành 3 phần, giữ `REFERENCES` 2 phần), rồi `diff` với `db/scripts/001_Init.sql` | **Khớp hoàn toàn**. Script không bị sửa tay sai chỗ nào |
| `grep -i 'drop\|alter\|delete\|truncate\|update '` trong script | Chỉ có `ON DELETE CASCADE` của FK. **Không có lệnh phá huỷ** |

## Đối chiếu yêu cầu
- [x] 3 bảng `Hub_Tool`, `Hub_ToolAccess`, `Hub_Admin` trong `dbo`. History ở `Hub__EFMigrationsHistory`.
- [x] Độ dài, nullable và default khớp overview §4. Unique `(ToolId, Kind, Value)`, index `(Kind, Value)`, unique `EmployeeCode`, FK cascade.
- [x] Script:
  - Dòng 1–2 là `USE [svn_pentaho];` và `GO`, không có BOM.
  - Mọi tên bảng dạng `[svn_pentaho].[dbo].[...]`, riêng `REFERENCES [dbo].[Hub_Tool]` giữ 2 phần (dòng 72).
  - Idempotent: history được guard bằng `OBJECT_ID`, mọi lệnh còn lại guard bằng `IF NOT EXISTS (... Hub__EFMigrationsHistory ...)`, cả script nằm trong 1 transaction.
  - Chỉ đụng bảng `Hub_*`, không đụng bảng `SVN_*` hay `Toast_*`.
- [x] Không có lệnh `sp_rename` hay `[sys]`. `EnsureSchema("dbo")` không sinh SQL, đúng với SQL Server.
- [x] `IsActive` có `HasSentinel(true)`, nên gán `false` vẫn được ghi xuống. Có test trên SQLite chứng minh.
- [x] Đặt tên bảng bằng `ToTable(...)` thay cho vòng lặp tiền tố của toast. Đúng: nếu dùng vòng lặp thì `HubAdmin` sẽ ra `Hub_HubAdmin`.
- [x] Test có ý nghĩa:
  - Model so với overview.
  - Snapshot so với model bằng `IMigrationsModelDiffer`, nên quên migration thì test fail.
  - Constraint chạy thật trên SQLite.
  - Có test riêng cho quy tắc script, áp dụng cho mọi file `.sql` sau này.

## Findings
| # | File:line | Mức | Vấn đề | Đề xuất |
|---|---|---|---|---|
| 1 | `tests/SigmaHub.Tests/SqlScriptTests.cs:44-47` | nit | Test chỉ kiểm theo từng dòng. Nếu sau này có `EXEC sp_rename N'[dbo]...` thì phải đổi thành `[svn_pentaho].[sys].[sp_rename]` (conventions §7), nhưng test chưa kiểm trường hợp này. | Khi có script rename đầu tiên thì thêm assert cho `sp_rename` và `[sys].` |
| 2 | `src/SigmaHub.Web/Data/HubDbContext.cs:42` | nit | `Kind` chưa có CHECK constraint (Dev đã ghi trong report). | Chấp nhận. Validate ở API (T-108) là đủ, đúng nguyên tắc tối thiểu |

Không có finding mức blocker, major hay minor. `CreatedBy nvarchar(20) NOT NULL` và default `Color = 'blue'` là lựa chọn hợp lý; tôi sẽ ghi vào overview khi cập nhật lần sau.

## Câu hỏi / rủi ro / việc còn lại
- User chạy `001_Init.sql` trên `svn_pentaho` bằng DBeaver Alt+X. Agent không chạy SQL.
- Hai finding của T-101 (`HubFactory` vẫn đọc `appsettings.json` của máy dev; `/error` chỉ map GET) vẫn chưa xử lý. Không chặn T-102, nhưng cần xử lý ở T-104/T-106.

STATUS: DONE T-102
