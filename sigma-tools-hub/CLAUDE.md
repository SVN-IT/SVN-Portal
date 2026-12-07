# sigma-tools-hub

Cổng tập trung tool/web nội bộ của Sigma, dạng lưới icon như app menu Viindoo. v1 đã xong (T-101..T-115, xem `.team/board.md`).
- **Trang chính:** nhân viên nhập mã `SVN` + 4 số, kiểm tra trên Viindoo (chỉ đọc), thấy tool được phép. Có tìm kiếm, VI/EN.
- **Admin:** CRUD tool, phân quyền (công khai ∪ phòng ban ∪ mã NV), quản lý admin. Super admin khai trong appsettings.
- Tool do admin tự thêm tay; **không** liên kết menu/app của Viindoo. Viindoo chỉ là nguồn dữ liệu nhân viên, thẻ, phòng ban (D29).
- Quyết định đã chốt: `.team/decisions.md`. Requirement: `docs/requirements/`. Thiết kế + ADR: `docs/architecture/`. Hướng dẫn chạy/deploy: `README.md`.

## Cách làm việc (từ D30: chế độ gọn)
- **Màn chat chính** vừa là PM vừa là dev: nhận yêu cầu, code trực tiếp, chạy test. Mặc định dùng Sonnet, việc khó mới dùng Opus.
- **QA** = opencode (model miễn phí), pane `qa` trên herdr, chạy trong worktree `../sigma-tools-hub-qa`. Dùng để chạy e2e/kiểm thử trước khi merge.
  Khởi động lại: `.team/bin/start-qa.sh`. Team đầy đủ (techlead/dev) chỉ bật lại khi có tính năng lớn: `.team/bin/start-team.sh`.
- **Review:** chỉ chạy `/code-review` khi đụng auth, phân quyền, DB/migration.
- **Việc nhỏ** (fix, chỉnh UI/text): branch → code + test → user duyệt → merge. Không cần task file/report.
  **Tính năng lớn:** viết spec ngắn trong `docs/requirements/`, user duyệt rồi mới code.
- Ngôn ngữ: trao đổi/docs tiếng Việt; code, comment, commit, branch tiếng Anh. Conventional Commits, branch `feat|fix/<slug>`.
  Không commit thẳng `main`, chỉ merge sau khi user duyệt. Không push nếu user không yêu cầu.

## Tech stack (theo khuôn `~/work/toast-sigma`)
- ASP.NET Core 8 MVC: `src/SigmaHub.Web` (feature folders `Features/<Tên>/`, dùng chung ở `Shared/`; không có `Controllers/`, `Views/`, `Areas/`).
  Test: `tests/SigmaHub.Tests` (xUnit), `tests/SigmaHub.E2E` (Playwright), `tests/js/`.
- Giao diện Vuexy (`wwwroot/themes/vuexy`), icon Tabler. i18n bằng resx `Shared/Resources/` (vi mặc định, en).
- EF Core + SQL Server `svn_pentaho.dbo`, bảng tiền tố `Hub_`. Máy dev dùng SQLite. Script SQL trong `db/scripts/` (idempotent, `USE [svn_pentaho]`).
- `appsettings.json` bị gitignore và được publish cùng app (D17); commit `appsettings.example.json`.

## Ràng buộc an toàn (bắt buộc)
- `~/work/toast-sigma`, `~/work/SVN-Portal`: **chỉ đọc tham khảo**. Không sửa, build hay chạy.
- **Không kết nối DB, không chạy SQL.** Chỉ viết `.sql` vào `db/scripts/` để user tự chạy.
- **Không ghi gì lên Viindoo.** Được chạy app với Viindoo thật ở chế độ chỉ đọc, mọi query phải có `limit`. Không in/lưu tên, mã NV, phòng ban hay dữ liệu cá nhân (D28).
- Không chép mật khẩu, chuỗi kết nối, secret thật vào repo, docs hay report.
- Không chạy lệnh phá huỷ (`rm -rf` ngoài thư mục build, `git push --force`, `git reset --hard`).
- Shell của user là fish.
