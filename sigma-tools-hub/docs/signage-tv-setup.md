# Cài TV và Pi cho trình chiếu

Hướng dẫn cho người lắp màn hình. Yêu cầu: TV hoặc Pi kết nối cùng mạng LAN với server, mở được `http://<server>/tv`.

## Cách hoạt động

- Trang `/tv` lần đầu hiện **mã ghép nối 6 số** và danh sách nội dung để chọn tay.
- Admin vào **Trình chiếu → Màn hình → Thêm màn hình**, nhập mã, đặt tên, chọn playlist. TV chiếu luôn.
- TV nhớ mình là màn nào (lưu trong trình duyệt). Tắt mở lại, mất điện, mất mạng một lúc đều tự chiếu tiếp đúng nội dung.
- Màn chưa ghép nối (hoặc màn để chế độ "Tự chọn trên TV"): chọn nội dung trên TV, lần sau mở `/tv` tự chiếu lại lựa chọn đó.
- Trên TV: bấm **OK** để hiện thanh điều khiển (trước / dừng / tiếp / bật tiếng / toàn màn hình / chọn nội dung),
  **trái / phải** để chuyển ảnh, **Back** để ẩn thanh. Thanh tự ẩn sau 5 giây.

## TV LG (webOS) và Hisense (VIDAA): dùng trình duyệt có sẵn

1. Mở app **Web Browser** (LG) / **Browser** (Hisense), vào `http://<server>/tv`.
2. Đặt trang này làm **trang chủ / trang khởi động** của trình duyệt (trong phần Cài đặt của trình duyệt), và thêm vào
   bookmark để mở lại nhanh.
3. Ghép nối với admin bằng mã trên màn hình.
4. Bấm **OK** rồi chọn **Toàn màn hình** (trình duyệt chỉ cho vào toàn màn hình sau khi có người bấm phím).
5. Nếu playlist có video bật tiếng: bấm **Bật tiếng** một lần (trình duyệt chặn tiếng khi chưa có ai bấm phím).

### Để TV bật lên là vào thẳng trang chiếu

TV gia đình **không có** cài đặt chính thức "mở trang web khi bật nguồn". Các cách nên thử, theo thứ tự:

- **LG:** bật **Quick Start+** (Cài đặt → Chung → Thiết bị / Hệ thống). Khi tắt bằng remote, TV chỉ ngủ; bật lại là về đúng
  app đang mở (trình duyệt đang chiếu). Tắt **Home tự khởi chạy** (Home Auto Launch) nếu TV có mục này để màn hình Home
  không đè lên. Không áp dụng khi rút điện / mất điện: lúc đó phải mở lại trình duyệt (trình duyệt sẽ vào trang chủ `/tv`
  và tự chiếu tiếp).
- **Hisense:** bật **Khởi động nhanh / Instant Power On** (Cài đặt → Hệ thống → Nguồn), cùng nguyên tắc với LG.
- Tên menu khác nhau theo đời TV. Hãy thử trên từng TV thật rồi ghi lại cách làm vào đây.

Muốn bật nguồn là chiếu 100%, kể cả sau khi mất điện: dùng **Pi** (bên dưới) hoặc một **Android TV box** cài app kiosk có
chế độ tự mở khi khởi động (ví dụ Fully Kiosk Browser, đặt Start URL là `http://<server>/tv`).

## Raspberry Pi (khuyên dùng cho màn hình quan trọng)

Pi chạy Chromium chế độ kiosk: bật nguồn là vào thẳng trang chiếu, toàn màn hình, **có tiếng ngay**, không cần remote.

1. Cài **Raspberry Pi OS (bản có Desktop)**, nối mạng, đăng nhập user thường (ví dụ `pi`).
2. Chép `deploy/pi/setup-kiosk.sh` lên Pi rồi chạy:
   ```bash
   chmod +x setup-kiosk.sh
   ./setup-kiosk.sh http://<server>/tv
   sudo reboot
   ```
3. Sau khi khởi động, màn hình hiện mã ghép nối. Admin nhập mã ở **Trình chiếu → Màn hình**.

Script làm những việc sau:
- Bật tự đăng nhập vào desktop và tắt tự tắt màn hình.
- Tạo `~/sigma-kiosk.sh`, chạy khi đăng nhập. Script này chờ server sẵn sàng rồi mở Chromium toàn màn hình, cho phát tiếng
  không cần bấm phím, và tự mở lại nếu Chromium bị tắt.

Đổi địa chỉ server: chạy lại script với địa chỉ mới.

## Định dạng file nên dùng

- **Video:** MP4 (H.264 + AAC), 1080p trở xuống. Trình duyệt TV đời cũ không phát được H.265/HEVC. Trang Thư viện sẽ cảnh báo
  khi trình duyệt của admin không đọc được video.
- **Slide PowerPoint:** trong PowerPoint chọn *File → Save As → PDF*, rồi upload file PDF. Thư viện giữ nó là một mục, TV chiếu
  lần lượt từng trang. Sửa slide xong thì xuất PDF lại và bấm **"Thay file"** trên mục đó (ở Thư viện hoặc trong trang sửa
  playlist): mọi playlist đang dùng tự cập nhật, không phải làm lại.
- **Ảnh:** JPG / PNG, tỉ lệ 16:9 (ví dụ 1920×1080) để kín màn hình. Ảnh khác tỉ lệ thì chọn cách hiển thị "Phủ kín" hoặc
  "Vừa khung" trong playlist.

## Xử lý sự cố

| Hiện tượng | Cách xử lý |
|---|---|
| `/tv` báo 403 | IP của TV không nằm trong `Signage:AllowedNetworks`. Thêm dải mạng đó vào `appsettings.json` trên server. |
| Màn hình "Mất kết nối" trong trang admin | TV tắt, mất mạng, hoặc trình duyệt bị đóng. TV báo về mỗi 30 giây. |
| Đổi playlist mà TV chưa đổi | Đổi sang playlist khác thì TV chuyển ngay; sửa nội dung playlist đang chiếu thì TV chờ hết mục đang chiếu. Trình duyệt quá cũ không nhận lệnh tức thì sẽ chậm tối đa 30 giây. Có thể bấm **Tải lại TV**. |
| Video không phát, TV nhảy sang mục khác | Định dạng video không hỗ trợ. Chuyển sang MP4 H.264. |
| Muốn TV về màn hình mã ghép nối | Bấm **Gỡ ghép nối** ở trang Màn hình. |
