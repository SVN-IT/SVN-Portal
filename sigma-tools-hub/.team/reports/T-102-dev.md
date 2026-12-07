# T-102 — dev — DONE

## Đã làm
- Tách branch `feat/T-102-data-model` từ `feat/T-101-skeleton`. Có 3 commit, chưa push:
  - `cc94206 feat: add Hub_Tool, Hub_ToolAccess and Hub_Admin data model`
  - `3c23a82 feat: add Init migration and 001_Init.sql script`
  - `7a09306 test: cover data model constraints and SQL script rules`
- Entity, đặt theo thư mục feature như overview §2:
  - `Features/Tools/Tool.cs`: hằng `DefaultIcon = "tabler-apps"`, `DefaultColor = "blue"`.
  - `Features/Tools/ToolAccess.cs`: kèm `ToolAccessKinds.Department` / `Employee`.
  - `Features/Admins/HubAdmin.cs`.
- `HubDbContext`:
  - `HasDefaultSchema("dbo")`. Tên bảng gán bằng `ToTable("Hub_" + ...)`: `Hub_Tool`, `Hub_ToolAccess`, `Hub_Admin`.
    Không dùng cách của toast (`Hub_` + tên class) vì class `HubAdmin` sẽ ra tên `Hub_HubAdmin`.
  - Độ dài và nullable khớp overview §4.
  - FK `ToolAccess → Tool` có cascade delete. Unique `(ToolId, Kind, Value)`, index `(Kind, Value)`, unique `Hub_Admin.EmployeeCode`.
  - Default ở DB: `Icon = 'tabler-apps'`, `Color = 'blue'`, `SortOrder = 0`, `IsActive = 1`, `IsPublic = 0`.
    `IsActive` dùng `HasSentinel(true)`, để khi gán `false` thì EF vẫn ghi `false` xuống, không bị default 1 của DB nuốt mất (có test).
- Migration `20261128022323_Init` nằm trong `Data/Migrations/`, sinh cho SQL Server qua `DesignTimeDbContextFactory`.
- `db/scripts/001_Init.sql`:
  - Sinh bằng `migrations script --idempotent`, rồi sửa tay theo quy tắc của toast: bỏ BOM, thêm `USE [svn_pentaho];` và `GO` ở đầu, đổi `[dbo].[` thành `[svn_pentaho].[dbo].[`.
  - `REFERENCES [dbo].[Hub_Tool]` vẫn giữ 2 phần. Script không có `sp_rename` hay `[sys]`.
- SQLite dev: `EnsureCreated` của `DevSqlite` tự tạo 3 bảng.
  - Đã chạy app thử: `hub-dev.db` có `Hub_Admin`, `Hub_Tool`, `Hub_ToolAccess`.
  - File cũ của T-101 chưa có bảng nào, nên DevSqlite tạo lại mà không cần sao lưu.
- **Không kết nối SQL Server và không chạy SQL.** User tự chạy script trong DBeaver bằng Alt+X.
- `dotnet-ef` đã có sẵn ở `~/.dotnet/tools/dotnet-ef` (8.0.11), không phải cài tool manifest.

## File thay đổi
- `src/SigmaHub.Web/Features/Tools/Tool.cs`, `ToolAccess.cs` (mới)
- `src/SigmaHub.Web/Features/Admins/HubAdmin.cs` (mới)
- `src/SigmaHub.Web/Data/HubDbContext.cs` (sửa)
- `src/SigmaHub.Web/Data/Migrations/20261128022323_Init.cs`, `.Designer.cs`, `HubDbContextModelSnapshot.cs` (sinh tự động)
- `db/scripts/001_Init.sql` (mới)
- `tests/SigmaHub.Tests/DataModelTests.cs`, `SqlScriptTests.cs` (mới)

Không thêm dependency.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `~/.dotnet/tools/dotnet-ef migrations add Init -p src/SigmaHub.Web -o Data/Migrations`: `Done.`
- `~/.dotnet/tools/dotnet-ef migrations script --idempotent -p src/SigmaHub.Web -o db/scripts/001_Init.sql`: OK, sau đó sửa tay như trên.
- `~/.dotnet/tools/dotnet-ef migrations has-pending-model-changes -p src/SigmaHub.Web`: `No changes have been made to the model since the last migration.`
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`: `Passed! - Failed: 0, Passed: 56, Skipped: 0, Total: 56`. Trong đó 25 test mới của T-102.
  Log có dòng `Failed executing DbCommand`: đó là test cố ý thử vi phạm unique.
- `dotnet format --verify-no-changes`: exit 0
- Test đã thêm:
  - Model có đúng 3 bảng `Hub_*` trong schema `dbo`.
  - Độ dài, nullable và kiểu `nvarchar(n)` của từng cột chuỗi.
  - Có đủ các index và cascade delete.
  - Snapshot migration khớp model, dùng `IMigrationsModelDiffer`; sửa model mà quên migration thì test fail.
  - Chạy trên SQLite:
    - Default được áp dụng.
    - `IsActive = false` được lưu đúng.
    - Ghi access trùng thì bị từ chối.
    - Xoá tool thì access của tool đó bị xoá theo.
    - Mã admin trùng thì bị từ chối.
  - Kiểm script:
    - Bắt đầu bằng `USE` và không có BOM.
    - Dùng tên 3 phần, trừ `REFERENCES`.
    - Chỉ đụng bảng `Hub_*`.
    - Có đủ guard idempotent và tạo đủ 3 bảng.

## Hướng dẫn QA
- Đọc `db/scripts/001_Init.sql`: dòng đầu là `USE [svn_pentaho];` rồi `GO`. Mọi tên bảng có dạng `[svn_pentaho].[dbo].[Hub_...]`, riêng `REFERENCES` giữ 2 phần. Mỗi lệnh nằm trong `IF NOT EXISTS (... Hub__EFMigrationsHistory ...)`.
- `dotnet test`, rồi chạy app dev và xem `hub-dev.db` có 3 bảng.
- Không chạy script trên SQL Server thật. Việc đó do user làm.

## Câu hỏi / rủi ro / việc còn lại
- Cột `CreatedBy` (cả 2 bảng) không được ghi độ dài trong overview. Tôi đặt `nvarchar(20)` NOT NULL cho giống `UpdatedBy`.
- `Color` có default `'blue'` ở cả C# và DB. Overview chỉ nêu ví dụ `blue`, chưa ghi default. T-107 (`ToolPalette`) sẽ validate khoá màu.
- Chưa có CHECK constraint cho `Kind` (chỉ nhận `department`/`employee`), vì overview không yêu cầu. Giá trị được validate ở API (T-108).
