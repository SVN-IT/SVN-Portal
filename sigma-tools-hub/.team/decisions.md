# Nhật ký quyết định của user

## 2026-11-28 — Chốt cho REQ-001 / kiến trúc v1
| # | Chủ đề | Quyết định |
|---|---|---|
| D1 | Phiên NV (máy dùng chung) | Nhớ tối đa 12 giờ. **Tự thoát sau 10 phút không thao tác.** Luôn có nút "Đổi người" nổi bật |
| D2 | Tool công khai / Viindoo lỗi | Chưa nhập mã vẫn **thấy ngay tool công khai**. Nhập mã thì thấy thêm tool theo phòng ban hoặc cá nhân. Viindoo lỗi thì vẫn dùng được tool công khai, kèm thông báo "không kiểm tra được mã, thử lại sau" |
| D3 | Đăng nhập admin | **Mã NV + mật khẩu**. Super admin khai mã NV và mật khẩu trong **`appsettings.json`**. Admin khác lưu hash trong DB |
| D4 | appsettings | **`appsettings.json` đưa vào .gitignore** (giống toast). Repo commit file mẫu `appsettings.example.json` không chứa secret |
| D5 | Đăng nhập NV | v1 **chỉ nhập mã NV**. Thiết kế phải để sau này **thêm mật khẩu cho NV dễ dàng**, không ảnh hưởng lớn (gom logic xác thực NV về một chỗ, không rải khắp code) |
| D6 | Mở tool | Mở ở tab mới |
| D7 | Icon | Chọn từ bộ Tabler + bảng màu cố định kiểu Odoo. Không upload ảnh |
| D8 | Nhóm tool | Nhóm là text tự do. Trang chính chia lưới theo nhóm. Tool không có nhóm xếp vào "Khác" |
| D9 | Log mở tool | Không ghi log ở v1 |
| D10 | Phòng ban | Gán cho phòng ban cha không tự bao phòng ban con |
| D11 | NV nghỉ việc | Chỉ NV đang active trên Viindoo mới hợp lệ. Quyền cũ vẫn giữ trong DB nhưng không còn tác dụng. Màn admin đánh dấu "không còn trên Viindoo" để admin dọn |
| D12 | Quản lý admin | Mọi admin đều được thêm hoặc xoá admin. Không ai xoá được chính mình. Super admin (trong config) không xoá được qua giao diện |
| D13 | Đặt tên | Project `SigmaHub` (`SigmaHub.Web`, `SigmaHub.Tests`). Tiền tố bảng `Hub_` |
| D14 | Bảo mật trang đích | Chấp nhận: hub chỉ ẩn hoặc hiện link. Màn admin ghi rõ điều này |
| D15 | Mã NV trên Viindoo | Lấy từ Thẻ (`hr.employee.category`) theo đúng quy tắc của toast-sigma |

## 2026-11-28 — GATE 1 + GATE 2
| # | Chủ đề | Quyết định |
|---|---|---|
| D16 | Duyệt | **GATE 1 (REQ-001 v1.1) và GATE 2 (kiến trúc v1.1, ADR-001..005, task T-101..T-110) đã được duyệt** |
| D17 | Publish appsettings | **`appsettings.json` được publish theo app giống toast** (đảo lại đề xuất "không publish" của Tech Lead). Vẫn gitignore, vẫn commit `appsettings.example.json` |
| D18 | Throttle | Theo đề xuất của Tech Lead: admin sai 5 lần theo (IP, mã) thì khoá 5 phút; `/enter` 20 lần mã không tồn tại theo IP trong 5 phút thì khoá 2 phút; mã đúng không bị tính |
| D19 | Đọc thử Viindoo | Cho phép Tech Lead đọc thử **một lần**: chỉ `search_read`/`search_count` trên `hr.employee`, `hr.department`, `hr.employee.category`, limit ≤ 50. Không ghi. Không lưu dữ liệu cá nhân vào repo |

## 2026-11-28 — Quy trình git & test
| # | Chủ đề | Quyết định |
|---|---|---|
| D20 | Docs trên git | Commit CLAUDE.md, `.team/`, `docs/` lên `main` |
| D21 | GATE 3 | Duyệt và merge **theo cụm task**, không duyệt từng task |
| D22 | E2E | **Dùng Playwright for .NET** cho test trình duyệt (`tests/SigmaHub.E2E`, QA sở hữu) |
| D23 | NV có 2 thẻ SVN | **User đã chốt (2026-11-29):** nhập mã nào trong các mã đó cũng nhận ra người đó |

## 2026-11-28 — Góp ý sau demo + tối ưu token
| # | Chủ đề | Quyết định |
|---|---|---|
| D24 | Đội hình | **Bỏ BA**: PM kiêm phần requirement. **QA chuyển sang opencode**, model miễn phí, chạy trong worktree `../sigma-tools-hub-qa`. **Tech Lead chuyển sang Sonnet.** Dev giữ Opus |
| D25 | Giao diện trang chính | Làm lại cho chỉn chu: đẹp, rõ ràng, thuận tiện. Trang sẽ được show cho khách hàng |
| D26 | Admin UI | Sửa lỗi hiển thị của modal xác nhận xoá, tham khảo cách toast-sigma đã xử lý lỗi tương tự. Icon và nút trong cột chức năng (sửa, xoá) style theo `/toast/admin/label-template` của toast |
| D27 | Đa ngôn ngữ | Giao diện có **tiếng Việt và tiếng Anh**, chuyển đổi được, mặc định tiếng Việt. Tool có thêm **tên tiếng Anh** và **nhóm tiếng Anh** (tuỳ chọn, trống thì dùng tên tiếng Việt) |
| D29 | Phạm vi Viindoo | Tool và trang web **do user tự thêm qua trang admin** (bảng `Hub_Tool`). **Không** liên kết với menu hay app của Viindoo, không đồng bộ tool từ Viindoo. Viindoo **chỉ là nguồn dữ liệu đọc**: nhân viên, thẻ mã NV, phòng ban |
| D30 | Chế độ gọn | Sau v1: bỏ pane dev và techlead. Màn chat chính kiêm PM + dev, mặc định Sonnet. Giữ QA opencode. Review bằng `/code-review` chỉ khi đụng auth/phân quyền/DB. Việc nhỏ không cần task file/report. Team đầy đủ bật lại bằng `start-team.sh` khi có tính năng lớn |
| D31 | Admin UI gọn | Bỏ ghi chú D14 (trang tools + modal phân quyền) và ghi chú trang admin; bỏ cột "Cập nhật" ở danh sách tool; route quản lý admin đổi `/admin/admins` → `/admin/accounts` (thay AC-44 về hiển thị ghi chú) |
| D32 | Nhân bản tool + bỏ thẻ chú thích | Nút **Nhân bản** (icon copy) ở mỗi dòng trang tools: mở modal thêm đã điền sẵn, tên thêm "(bản sao)"; khi lưu chép luôn cờ công khai + phòng ban + mã NV. Bỏ mọi thẻ chú thích (alert `role=note`) trong admin, gồm dòng quy tắc trong modal phân quyền |

## 2026-12-06 — Màn hình trình chiếu
| # | Chủ đề | Quyết định |
|---|---|---|
| D33 | Signage | Thêm tính năng trình chiếu cho TV sảnh/xưởng (thay USB), spec `docs/requirements/REQ-002-signage.md`. Mô hình: admin gán playlist cho màn hình, TV ghép nối bằng mã 6 số rồi tự chiếu; màn chưa ghép nối được chọn tay và nhớ lựa chọn. TV dùng trình duyệt LG/Hisense (một số gắn Pi). `/tv` không đăng nhập, giới hạn theo dải mạng LAN. Admin hub = admin signage. Giới hạn dung lượng file và tổng, cấu hình được. Chia 3 giai đoạn, làm giai đoạn 1 trước |
| D34 | PDF là một mục + "Thay file" | User không muốn PDF bị tách thành nhiều ảnh trong thư viện. Thư viện giữ mỗi PDF là một mục (file gốc + ảnh từng trang trên đĩa, số trang nằm trong tên file lưu nên **không cần script SQL**). Thêm vào playlist là thêm cả file, số giây = giây mỗi trang. Nút "Thay file" ở thư viện và trang sửa playlist: giữ tên, thẻ, vị trí trong playlist. Upload PDF mới tự tạo một playlist cùng tên chứa nó (ô tuỳ chọn bật sẵn) để gán ngay cho màn hình. Ảnh trang đã tách trước đây giữ nguyên là ảnh |
| D35 | Nút "Khởi động lại trang" | Bên cạnh "Tải lại TV" (làm mới trong trang, giữ toàn màn hình) thêm nút tải lại cả trang cho trường hợp deploy chỉ đổi CSS/HTML hoặc trang bị treo. Có hỏi xác nhận vì TV thoát toàn màn hình. Lệnh giữ trong bộ nhớ, không thêm cột DB |
