# ADR-002: Trang chính 1 màn hình; phiên NV 10 phút rảnh, tối đa 12 giờ; dữ liệu NV lấy từ Viindoo (cache)

- Trạng thái: Đã duyệt (GATE 2, 2026-11-28)
- Ngày: 28/11/2026 (v1.1 theo D1, D2, D11, D15)

## Context
- D2: chưa nhập mã vẫn thấy tool công khai. Form nhập mã nằm ngay trên trang chính. Viindoo lỗi thì vẫn dùng được tool công khai, kèm thông báo.
- D1: nhớ tối đa 12 giờ, tự thoát sau 10 phút không thao tác, nút "Đổi người" nổi bật. Máy ở xưởng dùng chung.
- D15: mã lấy từ Thẻ `hr.employee.category` theo quy tắc của toast. D11: chỉ NV active mới hợp lệ.
- Hầu hết thao tác ở trang chính (tìm kiếm, bấm mở tool ở tab mới) **không gửi request lên server**. Vì vậy server không tự biết người dùng còn đang thao tác hay không.

## Decision
**Trang:** chỉ có `GET /`. Không có trang `/enter` riêng. `POST /enter` và `POST /leave` xử lý xong thì redirect về `/` (PRG).
Anonymous thấy tool `IsActive && IsPublic`.

**Cookie `HubEmployee`:** cookie tách riêng khỏi cookie admin.
- Claim `code` và `signin_at` (giờ UTC lúc nhập mã).
- `ExpireTimeSpan = 10 phút`, `SlidingExpiration = true`, `IsPersistent = true`. Server hết hạn cookie sau 10 phút không có request.
  Đóng rồi mở lại trình duyệt trong khoảng đó thì vẫn nhận diện (AC-14).
- `OnValidatePrincipal`: nếu `now − signin_at > 12 giờ` thì `RejectPrincipal` và xoá cookie. Đây là trần cứng, sliding không vượt được.
- Server cấp lại cookie ở **mọi** request đã xác thực (`ShouldRenew = true` trong `OnValidatePrincipal`, T-104). Như vậy cookie hết hạn đúng 10 phút sau request cuối, chứ không theo mặc định quá nửa thời hạn của ASP.NET.
- `portal.js` gọi `POST /touch` (trả 204, hết phiên thì 401) theo kiểu **throttle cả đầu lẫn cuối, chu kỳ 1 phút**:
  - Có thao tác và lần touch trước cách ≥ 1 phút thì gửi ngay.
  - Nếu chưa đủ 1 phút thì hẹn **1 lần gửi bù** vào mốc `lastTouch + 1 phút`, chỉ khi từ lần touch trước tới giờ có thao tác mới.
  - Nhờ vậy lần touch cuối luôn xảy ra **sau** thao tác cuối (trễ tối đa 1 phút). Hạn ở server nằm trong khoảng [thao tác cuối + 10, thao tác cuối + 11] phút, không bao giờ sớm hơn timer client (AC-14b).
  - Timer client vẫn là bên quyết định đúng mốc 10 phút và gọi `/leave`. Khi tab bị đóng, server có thể giữ cookie lâu hơn tối đa 1 phút.
  - Lần gửi bù bị huỷ nếu tab đã gọi `/leave`. Nhận 401 thì reload về anonymous (PM-2).

**Timer client (`portal.js`):**
- Ghi `lastActivity = Date.now()` khi có `pointerdown`, `keydown`, `touchstart`, `scroll`, `mousemove` (throttle 1 giây).
- Mỗi 15 giây, và khi có `visibilitychange` hoặc `focus`, kiểm tra: nếu `Date.now() − lastActivity ≥ 10 phút` thì `POST /leave` rồi reload với thông báo "Đã tự thoát do không thao tác" (AC-13).
- So theo mốc thời gian chứ không đếm tick, vì tab ẩn có thể bị trình duyệt treo timer.
- Tab đã đóng hoặc máy ngủ thì cookie tự hết hạn ở server sau 10 phút. Lần mở sau sẽ không còn nhận diện (AC-15).
- Thao tác ở tab của tool khác không được tính là thao tác trên hub (REQ G7).
- **Nhiều tab hub dùng chung một bộ đếm (PM-2, REQ v1.2):** mốc thao tác cuối lưu ở `localStorage['hub.lastActivity']` (ghi kèm throttle 1 giây, đọc trong try/catch). Mỗi tab tính thời gian rảnh theo `max(mốc của tab, mốc trong localStorage)`, nên thao tác ở tab nào cũng đặt lại bộ đếm cho mọi tab. Tab nào phát hiện đủ 10 phút rảnh thì gọi `/leave` và ghi `localStorage['hub.leftAt']`. Các tab còn lại nghe sự kiện `storage` thì reload, không gọi `/leave` thêm lần nữa. Không dùng BroadcastChannel, vì sự kiện `storage` đủ dùng và chạy được trên trình duyệt cũ hơn. localStorage không dùng được (chế độ riêng tư) thì quay về đếm theo từng tab; cookie server 10 phút vẫn là chốt cuối.

**Viindoo:** `EmployeeDirectory` (singleton) lấy từ toast, thêm `department_id`, cache 1 giờ.
- Lỗi thì trả `Available = false` trong 1 phút. Khác toast: toast trả rỗng và cho qua.
- Mỗi `GET /` đều tra lại mã trong cache:
  - Mã không còn (nghỉ việc, D11) thì xoá cookie.
  - Viindoo lỗi thì coi như chưa nhận diện (chỉ tool công khai), hiện cảnh báo, giữ nguyên cookie (AC-5).

**Chống dò mã:** `LoginThrottle` (dùng chung với admin, `IMemoryCache`): mỗi IP được 20 lần "không tồn tại" trong 5 phút, vượt thì khoá IP 2 phút.
Ngưỡng cao hơn của admin vì cả xưởng có thể đi ra ngoài cùng 1 IP (NAT).

## Alternatives
- Chỉ dùng sliding 10 phút ở server, không có timer client: người đang tìm kiếm hoặc đọc lưới quá 10 phút sẽ bị thoát dù vẫn thao tác, và trang không tự làm mới. Không đạt AC-13.
- Chỉ dùng timer client: tab bị đóng hoặc máy ngủ thì cookie vẫn sống tới 12 giờ. Không đạt AC-15.
- Cookie phiên (không persistent): đóng trình duyệt là mất. An toàn hơn nhưng trái với AC-14.
- Lưu NV vào bảng và đồng bộ định kỳ: thêm bảng và job, không cần.
- Built-in `RateLimiter` cho `/enter`: chặn theo số request, không theo số lần sai. Dùng chung `LoginThrottle` với admin thì chỉ có 1 cơ chế.

## Consequences
- Mã NV **không phải** xác thực (D14). Rate limit chỉ làm việc dò chậm lại. Màn admin có ghi chú điều này.
- NV mới thêm trên Viindoo vào được sau tối đa 1 giờ.
- `/touch` sinh tối đa khoảng 1 request mỗi phút cho mỗi tab đang có người dùng. Không đáng kể.
- Trường hợp cả xưởng chung 1 IP: một người nhập sai nhiều lần có thể làm người khác bị khoá 2 phút. Chấp nhận ở v1. Ngưỡng là hằng số, dễ chỉnh.
