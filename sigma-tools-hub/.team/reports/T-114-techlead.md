# T-114 — techlead — DONE

## Đã làm
- Đọc CLAUDE.md, `.team/decisions.md` D24–D27, `overview.md`, `conventions.md`, ADR-001/005, code hiện có (`ToolVisibility`, `ToolRequests`, `ToolPalette`, `Program.cs`, JS).
- Viết `docs/architecture/ADR-006-i18n.md`: RequestLocalization chỉ cookie (mặc định vi, bỏ Accept-Language), `POST /culture` có whitelist + antiforgery + redirect nội bộ; một cặp resx dùng chung với key định danh; chuỗi JS qua khối `window.HubI18n` (key `Js.*`) và helper `hubT`; `Hub_Tool.NameEn`/`GroupNameEn` nullable (fallback, gom nhóm theo `GroupName` vi, tìm kiếm khớp cả hai tên); migration `AddToolEnglishNames` + `db/scripts/002_AddToolEnglishNames.sql` theo quy tắc toast; danh sách test; gợi ý chia 4 task.
- Cập nhật `overview.md` lên v1.2 (stack, thư mục, route, data model, portal, bảo mật, test).
- Không viết code, không chạm DB.

## File thay đổi
- `docs/architecture/ADR-006-i18n.md` (mới)
- `docs/architecture/overview.md` (sửa)
- `.team/reports/T-114-techlead.md` (mới)

## Kết quả kiểm tra
- Chỉ là tài liệu, không có lệnh build/test. Đã kiểm `overview.md` bằng script thay thế có assert từng đoạn (mỗi đoạn khớp đúng 1 lần).

## Câu hỏi / rủi ro / việc còn lại
- Quyết định do tôi chọn, PM/user có thể đổi: (1) `GroupNameEn` có mà `GroupName` trống thì báo lỗi; (2) gom nhóm theo `GroupName` vi, `GroupNameEn` chỉ để hiển thị; (3) đổi ngôn ngữ bằng POST thay vì GET.
- Phạm vi dịch gồm cả màn admin; nếu muốn chỉ dịch trang chính trước, bỏ task (d) trong gợi ý chia task.
- Thứ tự deploy: chạy script 002 trước, deploy app sau (nếu không sẽ lỗi `Invalid column name`).
- Chưa tạo file task nháp trong `.team/tasks/` vì task chỉ yêu cầu ADR + overview; báo nếu PM cần.
- Lưu ý: `.team/tasks/T-114.md` không tồn tại, tôi làm theo prompt.

STATUS: DONE T-114
