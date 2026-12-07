# ADR-003: Phân quyền: cờ `IsPublic` + 1 bảng `Hub_ToolAccess` dùng chung; đánh dấu mã hoặc phòng ban không còn trên Viindoo

- Trạng thái: Đã duyệt (GATE 2, 2026-11-28)
- Ngày: 28/11/2026 (v1.1 theo D10, D11, D14)

## Context
Quyền = công khai ∪ phòng ban ∪ từng mã NV. Không có deny. D10: phòng ban không kế thừa.
D11: quyền gán cho mã đã nghỉ vẫn giữ trong DB nhưng không có tác dụng, và màn admin phải đánh dấu để admin dọn. D14: hub chỉ ẩn hoặc hiện link.

## Decision
- `Hub_Tool.IsPublic` và `Hub_ToolAccess(ToolId, Kind ∈ {department, employee}, Value, Label)`, unique `(ToolId, Kind, Value)`.
- `ToolVisibility`: 1 query `IsActive && (IsPublic || Any(dept = deptId) || Any(emp = code))`. Anonymous thì chỉ có `IsActive && IsPublic`.
- Phòng ban so đúng id (D10).
- Quyền của mã đã nghỉ không có tác dụng mà không cần code riêng: NV không active thì không nhận diện được, nên không bao giờ query tới quyền đó.
- **Đánh dấu (D11):** khi trả danh sách và chi tiết tool cho admin, đối chiếu từng access với `EmployeeDirectory` hoặc `DepartmentDirectory` và trả thêm `orphan: true|false|null`
  (`null` nghĩa là Viindoo lỗi, không kết luận được). UI hiện nhãn "Không còn trên Viindoo" và nút xoá. Danh sách tool có cột cảnh báo "N quyền không còn trên Viindoo".
  Không xoá tự động. Logic đối chiếu là hàm thuần `AccessCheck.Mark(accesses, employees, departments)`, có unit test.
- Màn admin tool có ghi chú cố định: "Phân quyền chỉ quyết định hiển thị link, không bảo vệ trang đích" (D14).

## Alternatives
- 2 bảng riêng cho phòng ban và NV: nhiều code hơn, không thêm khả năng.
- Cột JSON trong `Hub_Tool`: không query ngược được, không có unique.
- Tự xoá quyền khi phát hiện mã không còn: lệch D11, và Viindoo lỗi tạm thời có thể làm mất quyền thật.

## Consequences
- Thêm loại quyền mới (ví dụ chức vụ) chỉ cần thêm giá trị `Kind`, không cần migration.
- Màn admin phụ thuộc cache Viindoo để đánh dấu. Viindoo lỗi thì không đánh dấu được, nhưng không đánh dấu sai.
