# Task board

| ID | Tiêu đề | Người làm | Trạng thái | Phụ thuộc |
|---|---|---|---|---|
| T-001 | REQ-001 v1.1 | ba | Done (GATE 1 ✓) | |
| T-002 | Kiến trúc v1.1 + ADR | techlead | Done (GATE 2 ✓) | |
| T-003 | Đọc thử Viindoo + cập nhật ADR-001 theo D17 | techlead | Done | |
| T-004 | Test plan TP-REQ-001 | qa | Done | |
| T-101 | Skeleton: sln, SigmaHub.Web, SigmaHub.Tests, Program.cs, Vuexy, _Layout + _PortalLayout, HubClock, DevSqlite rút gọn, appsettings.example.json | dev | Done (merged main) | GATE 2 |
| T-102 | Data model 3 bảng + migration Init + db/scripts/001_Init.sql | dev | Done (merged main) | T-101 |
| T-103 | Viindoo read-only: ViindooRpc rút gọn, EmployeeDirectory, DepartmentDirectory, ViindooStub | dev | Done (merged main) | T-101 |
| T-104 | LoginThrottle + EmployeeAuth + PortalController (/enter, /leave, /touch) + cookie 10 phút/12 giờ | dev | Done (merged main) | T-102, T-103 |
| T-105 | Trang chính: lưới tool theo quyền, nhóm, tìm kiếm bỏ dấu, tab mới, timer tự thoát | dev | Done (merged main) | T-104 |
| T-106 | Admin login: AdminAuth, logout, đổi mật khẩu, khoá tạm, OnValidatePrincipal | dev | Done (merged main) | T-102, T-103 |
| T-107 | Admin: CRUD tool + ToolPalette | dev | Done (merged main) | T-106 |
| T-108 | Admin: phân quyền tool + đánh dấu D11 + cảnh báo chưa gán + ghi chú D14 | dev | Done (merged main) | T-103, T-107 |
| T-109 | Admin: quản lý admin | dev | Done (merged main) | T-106 |
| T-110 | README + hướng dẫn deploy | dev | Done (merged main) | T-101..T-109 |

Trạng thái: Backlog → Todo → In progress → Review → QA → Waiting approval → Done
| T-111 | Đưa harness JS (timer, fold) vào tests/js + nit: ResponseCache NoStore cho Portal Index | qa (+dev cho nit) | Done (gộp vào T-112) | T-105 |
| T-112 | Dựng e2e Playwright for .NET (tests/SigmaHub.E2E) | qa | Done (merged main) | T-105 |
| T-113 | Làm lại giao diện trang chính + đa ngôn ngữ vi/en | dev | Done (merged main) | T-108, ADR-006 |
| T-114 | ADR-006 đa ngôn ngữ vi/en | techlead | Done | |
| T-115 | Admin: sửa modal xoá + style icon cột chức năng | dev | Done (merged main) | T-108 |
