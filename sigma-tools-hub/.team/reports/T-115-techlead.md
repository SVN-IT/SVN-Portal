# T-115 — techlead — DONE

## Đã làm
Review `2aff283`, `bdd40ba` (hash mới sau rebase; `T-115-dev.md` ghi hash cũ) trong worktree `../sigma-tools-hub-techlead` tại tip `feat/T-113-portal-i18n`. Không sửa code, không chạy app.

## Kết quả kiểm tra (tại tip T-113, gồm cả T-115)
- `dotnet build --no-incremental -warnaserror`: 0 Warning(s), 0 Error(s)
- `dotnet test`: Passed 338, Failed 0
- `dotnet format --verify-no-changes`: exit 0

## Đánh giá
- `wwwroot/js/shared/confirm.js` (`HubConfirm.danger`): cấu hình giống toast (`buttonsStyling:false`, `btn btn-danger` / `btn btn-label-secondary`, `focusCancel`, `icon:'warning'`). Tiêu đề qua `titleText` nên là chữ thuần, không render HTML. `html` do caller escape, đã ghi rõ trong comment, và `tools.js` dùng `esc(name)`. Đạt.
- Nút cột chức năng dùng `btn btn-sm btn-icon btn-label-<tone>` trong `d-flex gap-1`, có `title` và `aria-label`, sinh qua một hàm dùng chung cho màn Admins sau này. Đúng D26 (screenshot `admin-tools-pc-en.png` cho thấy 3 nút nền nhạt theo màu). Đạt.
- `AdminUiConventionTests` canh giữ việc dùng helper và class nút. Đạt.
- Chưa tự xem được modal xoá trên trình duyệt (ảnh T-115 chỉ nằm trong scratchpad của dev), nên nhờ QA xác nhận bằng mắt: tiêu đề căn giữa, 2 nút cách đều, nền mờ.

## Findings
- nit: bảng admin (ảnh T-113) hiện badge "Public" ở cả cột Trạng thái lẫn cột Phân quyền, trùng nhau. Có thể bỏ ở một cột (không chặn).

## Câu hỏi / rủi ro
- Không có.

STATUS: DONE T-115
