# T-113 — techlead — DONE

## Đã làm
Review `e3438c8`, `6cbd5fb`, `dc0532d` (+ ảnh `12a069a`) trên worktree `../sigma-tools-hub-techlead` tại tip `feat/T-113-portal-i18n`. Đối chiếu ADR-006, script 002, XSS, chuỗi i18n, 12 ảnh ở `docs/qa/screenshots/T-113`. Không sửa code, không chạy app. Đã đánh dấu **ADR-006 = Đã duyệt** (PM duyệt thay user, D27) và ghi vào ADR chỗ lệch khi cài đặt; `overview.md` cập nhật "đã duyệt".

## Kết quả kiểm tra
- `dotnet build --no-incremental -warnaserror`: 0 Warning(s), 0 Error(s)
- `dotnet test`: Passed 338, Failed 0
- `dotnet format --verify-no-changes`: exit 0

## Đối chiếu ADR-006
- **Culture:** chỉ `CookieRequestCultureProvider` (`HubCulture.Configure`), mặc định vi, bỏ Accept-Language/query. `POST /culture`: `[AllowAnonymous]`, antiforgery, whitelist `vi|en` (khác thì 400, không ghi cookie), cookie 1 năm, `HttpOnly`, `SameSite=Lax`, `Secure` theo request, `IsEssential`, redirect qua `Url.IsLocalUrl` còn lại về `~/`. Đạt, có test đủ các URL độc (`//`, `/\`, tuyệt đối).
- **Resource:** một cặp resx, 167 key, test bảo đảm cùng bộ key, không rỗng, khớp placeholder, và mọi key dùng trong code đều tồn tại. TempData chứa key, view chỉ dịch key đã biết. Đạt.
- **JS:** `window.HubI18n` chỉ gồm key `Js.*` qua `Json.Serialize` (mã hoá an toàn trong `<script>`), `hubT` thay `{n}`. Không còn chuỗi Việt cứng trong JS. Đạt.
- **Lệch ADR (chấp nhận):** marker `SharedResource` ở namespace `SigmaHub.Web`, file `SharedResourceMarker.cs`. Lý do hợp lý (tên resource ghép theo namespace, và quy ước DependentUpon của MSBuild). Đã ghi vào ADR-006.
- **Dữ liệu:** `NameEn`/`GroupNameEn` nvarchar(100) null; fallback `ToolText.Pick`; gom nhóm theo `GroupName` vi, tên nhóm en lấy `GroupNameEn` đầu tiên theo (SortOrder, Id); "Khác/Other" luôn cuối; nhóm en không có nhóm vi thì lỗi. Đúng ADR. Tìm kiếm khớp cả `data-name` và `data-name-alt`. Đạt.
- **Script 002:** idempotent theo `MigrationId`, đủ `USE [svn_pentaho]; GO`, tên 3 phần `[svn_pentaho].[dbo].[...]`, chỉ 2 `ALTER TABLE ADD ... NULL` + insert history, không UPDATE/DROP, không sửa 001, không có `sp_rename`. Đúng quy tắc toast. Đạt. Thứ tự deploy: **chạy 002 trước, deploy app sau**.
- **XSS:** portal render `data-name`, `data-name-alt`, `title` bằng Razor (encode), không có `Html.Raw` trong Features/Shared. `tools.js` dùng `esc()` cho `name`, `nameEn`, `groupName`, `groupNameEn`; danh sách mã dùng `textContent`. Có test tên EN chứa HTML bị encode ở portal. Đạt.
- **D29:** không thấy code liên kết/đồng bộ tool với menu Viindoo; tool chỉ từ `Hub_Tool`, Viindoo chỉ đọc NV/thẻ/phòng ban. Đạt.
- **Ảnh:** portal vi/en (lưới nhóm, đếm số, lời chào), admin en, modal đều ổn; dữ liệu demo do dev tự đặt, không phải dữ liệu thật (D28). Tên phòng ban "Sản xuất / Line 1" hiện ở bản en vì là dữ liệu Viindoo, đúng thiết kế.

## Findings
- nit: badge "Public" lặp ở cột Trạng thái và Phân quyền (bảng admin). Tuỳ bỏ một chỗ.
- nit: tên người dùng ở sidebar admin bị cắt ("SVN09...") ở 1440px, chỉ là thẩm mỹ.

## Câu hỏi / rủi ro / việc còn lại
- PM ghi thứ tự deploy (002 trước app) vào README/T-110.
- QA kiểm bằng trình duyệt: chuyển ngôn ngữ giữ qua F5, phím `/` và điều hướng mũi tên ở trang chính, Select2 trong modal ở en, tìm chéo ngôn ngữ.
- `hub-dev.db` cũ sẽ bị DevSqlite sao lưu rồi tạo lại (dev đã nêu).

STATUS: DONE T-113
