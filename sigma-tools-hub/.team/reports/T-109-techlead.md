# T-109 — techlead — DONE

Review commit `8a85d00` + `14985a2` (branch `feat/T-109-admin-mgmt`). Worktree `../sigma-tools-hub-techlead`, detached tại `14985a2`.

## Kết quả kiểm tra (tự chạy lại)
- `dotnet build --no-incremental -warnaserror`: 0 Warning, 0 Error
- `dotnet test`: `Passed! Failed: 0, Passed: 364, Total: 364` (khớp report dev). Các dòng "Failed executing DbCommand" trong log là của test cố ý đụng unique index (đường "đã là admin"), không phải test fail.
- `dotnet format --verify-no-changes`: exit 0

## Các điểm được yêu cầu kiểm
| Điểm | Kết luận | Căn cứ |
|---|---|---|
| Không tự xoá được mình (AC-35) | OK | `AdminsController.cs` `Delete`: chặn khi `admin.EmployeeCode == CurrentCode`; UI ẩn nút (`canDelete=false`); có test |
| Không xoá được super admin (AC-36, AC-39) | OK | `Delete`/`ResetPassword` chặn mã nằm trong `ValidEntries()`. `AdminList` chỉ ra 1 dòng super, bản ghi DB trùng mã không có `Id` trên UI nên không thao tác được; gọi thẳng API cũng bị từ chối (có test) |
| Đặt lại mật khẩu đổi stamp, phiên cũ bị đá | OK | `SetPassword` luôn tăng `PasswordChangedAt` (kể cả cùng tick); `IsStillValidAsync` so stamp mỗi request. Xoá admin → `admin == null` → phiên bị đá (AC-34). Có test cả hai |
| Hash | OK | `PasswordHasher<HubAdmin>` (PBKDF2), không log/echo mật khẩu, mật khẩu không nằm trong response |
| i18n | OK | 33 key vi/en, không còn chuỗi cứng trong view/JS; `LocalizationTests` pass; lỗi server trả qua `IStringLocalizer` |
| XSS | OK | Toàn bộ dữ liệu động trong `admins.js` qua `esc()` (mã, tên, người thêm, tooltip, aria-label, `data-code`); chuỗi chèn vào `HubConfirm.danger` html đã `esc`; `textContent` cho tên tra cứu và `resetWho`. Razor tự encode. Tên lấy từ Viindoo/DB không thể chèn HTML |
| Khác | OK | `[Authorize]` cả controller; mọi POST có `ValidateAntiForgeryToken` (test 400/401); thêm admin bắt buộc mã active trên Viindoo, Viindoo lỗi thì từ chối; race thêm trùng được bắt |

## Findings
Không có blocker/major.

- **minor** `AdminsController.cs` (`Add`, khối `catch (DbUpdateException)`): mọi `DbUpdateException` đều báo "đã là admin", có thể che lỗi DB khác (mất kết nối, v.v.). Đề xuất: chỉ trả "Exists" khi kiểm lại `AnyAsync` thấy mã đã tồn tại, còn lại để lỗi nổi lên.
- **nit** `AdminRequests.cs` `PasswordRequest.Check`: chỉ có độ dài tối thiểu, không có tối đa (nhất quán với đăng nhập và đổi mật khẩu hiện có, nên không bắt sửa ở task này). Nếu muốn, đặt trần chung (ví dụ 128) ở một chỗ cho cả ba luồng.
- **nit (thiết kế, không sửa)** Mọi admin đặt lại được mật khẩu của admin khác mà không cần nhập lại mật khẩu của mình: về bản chất cho phép chiếm tài khoản ngang hàng. Phù hợp D12 (admin ngang quyền) và ADR-004; ghi nhận để user biết, không cần đổi.
- **nit** Trong `AdminList.Build`, tham số `employees` của super admin chỉ dùng để lấy tên; không ảnh hưởng đúng sai.

## Câu hỏi / rủi ro / việc còn lại
- Không có. Nút đóng (X) lệch của modal nhỏ dev đã nêu là thẩm mỹ, để PM/dev quyết.
- QA có thể test theo hướng dẫn trong `.team/reports/T-109-dev.md`.

STATUS: DONE T-109
