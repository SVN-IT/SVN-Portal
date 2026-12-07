# REQ-002: Màn hình trình chiếu (signage)

- Phiên bản: v1.1 (v1.0 user duyệt 2026-12-06; v1.1 ngày 2026-12-07: PDF là một mục, thêm "Thay file")
- Nguồn quyết định: `.team/decisions.md` D33

## Bối cảnh & mục tiêu
Công ty có TV ở sảnh và trong xưởng để chiếu ảnh, video, slide. Hiện phải chép file vào USB rồi cắm vào TV.
Hiện có 2 TV với 2 nội dung khác nhau, sau này có thể thêm. TV chạy bằng **trình duyệt có sẵn của LG / Hisense**, một số TV sẽ gắn **Pi**.

Mục tiêu:
1. Đổi nội dung trên TV từ trang admin, không cần USB.
2. Admin theo dõi được TV nào đang bật, đang chiếu gì.
3. TV chỉ cần cài một lần, sau đó tự chạy, tự cập nhật, mất điện bật lại vẫn tự chiếu tiếp.

## Cách vận hành
1. Admin upload file vào **Thư viện**, ghép thành **Danh sách phát** (playlist).
2. Trên TV mở địa chỉ `/tv` (đặt làm trang chủ của trình duyệt TV). Lần đầu TV hiện **mã ghép nối 6 số**.
3. Admin vào **Màn hình** → "Thêm màn hình" → nhập mã đó, đặt tên ("Sảnh tầng 1") và chọn playlist. TV bắt đầu chiếu ngay.
4. Sau đó admin đổi playlist hoặc sửa nội dung playlist, TV tự cập nhật.

Ngoài ra, màn hình chưa ghép nối (laptop phòng họp, TV mới) có thể **tìm và chọn tay** một playlist hoặc một file để chiếu. Lựa chọn được nhớ, lần sau mở `/tv` là tự chiếu lại.
Màn hình đã ghép nối nhưng admin để nội dung là "Tự chọn trên TV" cũng chiếu theo lựa chọn trên TV.
Trang chính của hub có nút **Trình chiếu** (thanh trên cùng, và chân trang trên điện thoại) mở thẳng trang chọn nội dung `/tv?pick=1`.

## Phạm vi
**Giai đoạn 1 (làm trong đợt này)**
- Thư viện file: ảnh, video, PDF (mỗi PDF là một mục, TV chiếu lần lượt từng trang).
- Playlist: sắp thứ tự, thời gian hiển thị, cách vừa khung, tiếng.
- Màn hình: ghép nối bằng mã, gán playlist, trạng thái online, tải lại từ xa.
- Trình phát `/tv`: tự chiếu, tự cập nhật, tìm và chọn tay khi chưa ghép nối.

**Giai đoạn 2**: lịch theo giờ / thứ, lưu file trên máy TV để chiếu khi mất mạng (nếu trình duyệt TV hỗ trợ), xoay dọc.
**Giai đoạn 3**: chữ chạy, thông báo khẩn đè lên mọi màn, mục là trang web / YouTube, API cho Pi.

**Ngoài phạm vi**
- File PowerPoint `.pptx` trực tiếp. Trong PowerPoint chọn *Save As → PDF* rồi upload PDF.
- Tự chuyển định dạng video trên server. Chỉ nhận MP4 (H.264 + AAC) và WebM; file khác báo lỗi và hướng dẫn chuyển.
- Phân quyền riêng cho signage: mọi admin của hub đều quản lý được signage.

## User stories
- US-1: Là admin, tôi muốn upload nhiều ảnh/video/PDF một lúc và tìm lại chúng dễ dàng.
- US-2: Là admin, tôi muốn ghép file thành playlist, chỉnh thứ tự, thời gian và cách hiển thị từng mục.
- US-3: Là admin, tôi muốn chọn nhiều ảnh rồi bấm một nút để tạo ngay một slide.
- US-4: Là admin, tôi muốn gán playlist cho từng TV và thấy TV nào đang online, đang chiếu gì.
- US-5: Là người lắp TV, tôi muốn ghép TV với hệ thống chỉ bằng một mã ngắn, không phải gõ link dài bằng remote.
- US-6: Là người xem, tôi muốn TV chiếu toàn màn hình, liên tục, không hiện thanh điều khiển hay lỗi.
- US-7: Là người dùng laptop phòng họp, tôi muốn tìm và chọn một playlist hoặc file để chiếu ngay.

## Acceptance criteria

### Thư viện (`/admin/media`)
- AC-1 (US-1): Kéo thả hoặc chọn nhiều file; mỗi file có thanh tiến trình; xong thì xuất hiện trong lưới thư viện với ảnh thu nhỏ.
- AC-2 (US-1): Nhận ảnh `jpg, png, webp, gif`, video `mp4, webm`, `pdf`. File khác hoặc vượt giới hạn dung lượng thì báo lỗi rõ ràng, không lưu.
- AC-3 (US-1, sửa ở v1.1): Upload PDF thì thư viện có **một mục** (tên file, ảnh trang đầu, số trang), tải lại được file gốc.
  Trình duyệt của admin vẫn chuyển mỗi trang thành ảnh (TV không hiển thị được PDF), nhưng các ảnh trang không hiện riêng trong
  thư viện. Thêm PDF vào playlist là thêm cả file; số giây của mục đó là **giây mỗi trang**. Tối đa 300 trang.
  Upload PDF mới thì tự tạo luôn một playlist cùng tên chứa file đó, để gán ngay cho màn hình (ô tuỳ chọn bật sẵn, bỏ chọn được).
- AC-3b (US-1, v1.1): Mỗi mục trong thư viện và mỗi dòng trong trang sửa playlist có nút **"Thay file"**: tải lên bản mới, giữ
  nguyên tên, thẻ và vị trí trong mọi playlist. TV đang chiếu playlist đó đổi sang bản mới sau lượt hiện tại; TV đang chiếu
  riêng file đó đổi ngay. Bản cũ bị xoá khỏi ổ đĩa.
- AC-4 (US-1): Ô tìm kiếm theo tên (không phân biệt hoa thường / dấu); lọc theo loại ảnh / video; lọc theo thẻ.
- AC-5 (US-1): Mỗi file hiện kích thước, dung lượng, độ phân giải, thời lượng (video), số playlist đang dùng nó. Đổi tên và gắn thẻ được.
- AC-6 (US-1): Xoá file đang nằm trong playlist thì phải xác nhận, kèm tên các playlist bị ảnh hưởng. Xoá xong thì gỡ mục đó khỏi các playlist.
- AC-7 (US-1): Thanh dung lượng: đã dùng / giới hạn tổng. Vượt giới hạn tổng thì chặn upload.

### Playlist (`/admin/playlists`)
- AC-8 (US-2): Tạo, đổi tên, nhân bản, xoá playlist. Không xoá được playlist đang gán cho màn hình (phải đổi màn hình trước).
- AC-9 (US-2): Thêm mục bằng cách chọn từ thư viện (chọn nhiều, có tìm kiếm). Kéo thả để sắp thứ tự.
- AC-10 (US-2): Mỗi mục chỉnh được:
  - thời gian hiển thị (ảnh: mặc định theo playlist, 10 giây; video: chạy hết, hoặc cắt ở N giây);
  - cách vừa khung: **Vừa khung** (giữ tỉ lệ, viền đen), **Phủ kín** (giữ tỉ lệ, cắt bớt), **Kéo giãn**;
  - tiếng (video): bật / tắt.
- AC-11 (US-2): Cài đặt chung của playlist: thời gian ảnh mặc định, hiệu ứng chuyển (không / mờ dần), màu nền.
- AC-12 (US-3): Ở thư viện, chọn nhiều ảnh → "Tạo slide" → nhập tên → ra playlist theo thứ tự đã chọn.
- AC-13 (US-2): Nút **Xem trước** mở trình phát của playlist trong modal / tab mới, giống hệt trên TV.

### Màn hình (`/admin/screens`)
- AC-14 (US-4, US-5): "Thêm màn hình" → nhập mã 6 số đang hiện trên TV, tên, vị trí, playlist. Mã sai hoặc hết hạn (10 phút) thì báo lỗi.
- AC-15 (US-4): Danh sách màn hình: tên, vị trí, playlist, trạng thái **Online** (báo về trong 2 phút gần nhất) / **Offline** kèm "lần cuối thấy lúc ...", mục đang chiếu.
- AC-16 (US-4): Đổi playlist của màn hình → TV chuyển sang nội dung mới trong vòng 1 phút.
- AC-17 (US-4): Nút **Tải lại TV** → TV làm mới trình chiếu ngay (tải lại nội dung, không tải lại trang, giữ toàn màn hình).
- AC-17b (US-4, v1.1): Nút **Khởi động lại trang** (hỏi xác nhận) → TV tải lại cả trang, nhận giao diện mới sau deploy. TV thoát
  toàn màn hình (LG/Hisense cần bấm phím trên điều khiển). Lệnh chỉ giữ trong bộ nhớ app: app khởi động lại không làm TV nào tải lại.
- AC-18 (US-4): **Gỡ màn hình** → TV đó trở về màn hình hiện mã ghép nối.

### Trình phát (`/tv`)
- AC-19 (US-5): TV chưa ghép nối: hiện mã 6 số to, rõ, đọc được từ xa, kèm danh sách playlist có ô tìm kiếm để chọn tay (US-7). Mã tự đổi khi hết hạn.
- AC-20 (US-6): TV đã ghép nối: chiếu playlist được gán, lặp vô hạn, không hiện con trỏ, thanh điều khiển hay chữ thừa. Trang tự chiếm toàn bộ khung trình duyệt.
- AC-21 (US-6): Nhấn OK / Enter / chạm màn hình thì hiện thanh nhỏ (tạm dừng, trước, sau, toàn màn hình, thoát), tự ẩn sau 5 giây.
- AC-22 (US-6): Sửa playlist đang chiếu thì TV chuyển sang bản mới **sau khi hết mục đang chiếu**, không cắt ngang. Đổi sang playlist / file khác thì chuyển ngay.
- AC-22b: Thay đổi của admin (đổi playlist, tải lại, gỡ, sửa nội dung) tới TV **ngay lập tức** qua Server-Sent Events (`/tv/api/events`); TV không hỗ trợ thì vẫn hỏi lại mỗi 30 giây.
- AC-23 (US-6): Một file lỗi thì bỏ qua ngay; file không tải xong trong 20 giây cũng bị bỏ qua (video lớn qua mạng xưởng cần thời gian hơn 5 giây như bản nháp). Chiếu mục tiếp theo. Mọi mục đều lỗi thì hiện màn hình chờ có logo, tự thử lại mỗi phút.
- AC-24 (US-6): Mất mạng thì TV tiếp tục chiếu những gì đã tải; có mạng lại thì tự đồng bộ. Tối đa 1 lần/ngày, lúc 3 giờ sáng, TV tự tải lại trang để tránh treo lâu ngày.
- AC-25 (US-6): Trình duyệt chặn video có tiếng khi chưa có người bấm, nên video được phát tắt tiếng. Màn hình có bật tiếng thì hiện nút "Bật tiếng" một lần; bấm một lần là giữ tiếng (Pi chạy kiosk có tiếng ngay).
- AC-26 (US-7): Chọn tay một playlist hoặc file → chiếu ngay; lựa chọn được nhớ trên trình duyệt đó và tự chiếu lại lần sau. Có nút "Chọn nội dung khác".
- AC-27: Chạy được trên trình duyệt có sẵn của LG webOS / Hisense VIDAA đời từ khoảng 2019. JS của trình phát viết theo cú pháp cũ (ES5), không phụ thuộc thư viện nặng.

### Truy cập
- AC-28: `/tv` không cần đăng nhập nhưng chỉ mở được từ các dải mạng trong `Signage:AllowedNetworks` (để trống = các dải mạng nội bộ; `"*"` = mọi nơi). Ngoài dải thì trả 403.
- AC-29: File trong thư viện chỉ tải được qua `/tv` và trang admin, theo cùng quy tắc mạng. Video hỗ trợ tua (HTTP range).

## Quy tắc nghiệp vụ
1. Màn hình nhận diện bằng **mã bí mật dài** lưu trên trình duyệt TV (localStorage + cookie). Mã 6 số chỉ dùng để ghép nối, hết hạn sau 10 phút, chỉ dùng được một lần.
2. TV báo về server mỗi **30 giây**: kèm mục đang chiếu; nhận lại phiên bản nội dung và lệnh tải lại nếu có.
3. File lưu trên ổ đĩa server, thư mục `Signage:StoragePath` (trống = `C:\ProgramData\SigmaHub\Media`), **nằm ngoài thư mục site**, để unzip bản deploy mới không xoá mất file. DB chỉ lưu thông tin file. Tên file ngẫu nhiên nên TV được cache lâu dài.
4. Giới hạn trong `appsettings.json`: `Signage:MaxFileMb` (mặc định 500), `Signage:MaxTotalGb` (mặc định 50).
5. Ảnh thu nhỏ, kích thước, thời lượng video do **trình duyệt admin** tạo lúc upload (canvas), server không cần thư viện xử lý ảnh/video.

## Dữ liệu (script `db/scripts/003_AddSignage.sql`)
| Bảng | Cột chính |
|---|---|
| `Hub_Media` | Id, Name, Kind (image/video), StoredFile, ContentType, SizeBytes, Width, Height, DurationSec, Tags, HasThumb, CreatedAt/By |
| `Hub_Playlist` | Id, Name, ImageSeconds, Transition, Background, Version, UpdatedAt/By |
| `Hub_PlaylistItem` | Id, PlaylistId, MediaId, SortOrder, DurationSec, Fit, Muted |
| `Hub_Screen` | Id, Name, Location, TokenHash, PlaylistId, LastSeenAt, NowPlaying, ReloadRequestedAt, CreatedAt/By |

Mã ghép nối giữ trong bộ nhớ server (một server IIS), không lưu DB.

## Deploy
- Thêm `web.config` vào project để nâng giới hạn upload của IIS (`maxAllowedContentLength`) cho đúng `Signage:MaxFileMb`.
- Tạo thư mục `Signage:StoragePath` trên server và cấp quyền ghi cho app pool.
- `publish.sh` kiểm tra thêm: `Signage:StoragePath` trống hoặc là đường dẫn tuyệt đối; `web.config` còn giới hạn upload.
- Cài TV / Pi: `docs/signage-tv-setup.md`, script Pi `deploy/pi/setup-kiosk.sh`.

## Câu hỏi đã chốt
- Q1: Pi gắn vào TV chỉ dùng để chiếu (user, 2026-12-06).
