# REQ-001: sigma-tools-hub — cổng tập trung tool nội bộ

- Phiên bản: v1.3 (T-007: thêm AC-49 và quy tắc nghiệp vụ #12 theo review T-104 finding 4; v1.2 T-005: chỉ làm rõ theo câu hỏi của QA, không đổi phạm vi đã duyệt ở GATE 1; v1.1 áp dụng D1–D15, đã duyệt GATE 1 ngày 2026-11-28)
- Task: T-001
- Tác giả: ba
- Nguồn quyết định: `.team/decisions.md`

## Bối cảnh & mục tiêu
Công ty Sigma có nhiều tool / web nội bộ (ví dụ Toast, các trang báo cáo) nằm rải rác ở các địa chỉ khác nhau; nhân viên và công nhân phải nhớ từng URL.
sigma-tools-hub là **một cổng duy nhất**, giao diện lưới icon giống app menu Viindoo/Odoo: nhập mã nhân viên → thấy đúng các tool mình được xem → bấm để mở.

Mục tiêu:
1. Công nhân / nhân viên vào một địa chỉ duy nhất và tìm thấy tool cần dùng trong vài giây, không cần tài khoản riêng.
2. Admin quản lý danh sách tool và quyền xem mà không cần sửa code.
3. Danh tính nhân viên lấy từ Viindoo (nguồn sự thật, chỉ đọc); hub không tạo bản sao danh sách nhân viên.

Thông tin nền từ toast-sigma (chỉ đọc): mã `SVNxxxx` không phải field của `hr.employee` mà nằm ở **Thẻ** (`category_ids` → `hr.employee.category.name`). Dữ liệu thật có thẻ sai dạng, có dấu cách, mã trùng nhiều bản ghi, và công nhân chưa có thẻ đúng dạng (xem Quy tắc nghiệp vụ #2, D15).

## Người dùng / actor
| Actor | Mô tả |
|---|---|
| Nhân viên / công nhân | Người dùng trang chính. Có mã `SVN` + 4 số, thường dùng máy dùng chung ở xưởng. |
| Admin | Nhân viên có mã nằm trong danh sách admin; đăng nhập trang admin bằng mã NV + mật khẩu. |
| Super admin | Admin khởi tạo, mã NV và mật khẩu khai trong `appsettings.json`; không xoá được qua giao diện. |
| Viindoo | Hệ thống ngoài, nguồn thông tin nhân viên và phòng ban (chỉ đọc). |

## Phạm vi
**Trong phạm vi**
- Trang chính: xem tool công khai ngay khi vào; nhập mã NV, kiểm tra trên Viindoo, hiển thị lưới tool được phép xem chia theo nhóm, ô tìm kiếm, bấm để mở tool ở tab mới; tự thoát khi không thao tác; nút "Đổi người".
- Trang admin: đăng nhập admin; CRUD tool (tên, URL, icon Tabler, màu, nhóm, thứ tự, bật/tắt); phân quyền (công khai / phòng ban / từng mã NV); quản lý danh sách admin; đánh dấu nhân viên không còn trên Viindoo.
- Quyền xem cuối cùng = công khai ∪ phòng ban ∪ cá nhân.

**Ngoài phạm vi (v1)**
- Bảo vệ các trang đích: hub **chỉ ẩn / hiện link** (D14).
- Mật khẩu cho nhân viên ở trang chính (D5: để sau, nhưng thiết kế phải cho phép thêm dễ dàng).
- Single sign-on / truyền danh tính sang tool đích.
- Ghi log ai mở tool (D9).
- Upload ảnh icon (D7).
- Phòng ban cha tự bao phòng ban con (D10).
- Chức năng admin "xem thử với tư cách mã NV khác" (để sau v1).
- Ghi bất cứ thứ gì lên Viindoo; quản lý nhân viên / phòng ban (làm trên Viindoo).

## User stories
- US-1: Là nhân viên, tôi muốn nhập mã `SVN` + 4 số của mình để hệ thống nhận ra tôi và hiện thêm các tool tôi được xem.
- US-2: Là nhân viên, tôi muốn thấy các tool dạng lưới icon có tên, màu, chia theo nhóm để nhận ra và bấm nhanh.
- US-3: Là nhân viên, tôi muốn tìm tool theo tên để khỏi phải cuộn khi có nhiều tool.
- US-4: Là nhân viên, tôi muốn bấm vào tool để mở trang web của tool đó ở tab mới.
- US-5: Là admin, tôi muốn đăng nhập trang admin bằng mã NV và mật khẩu để quản lý hub an toàn.
- US-6: Là admin, tôi muốn thêm, sửa, xoá, bật/tắt tool và sắp xếp thứ tự để danh sách luôn đúng.
- US-7: Là admin, tôi muốn đặt tool công khai, hoặc gán theo phòng ban, hoặc gán cho từng mã NV để kiểm soát ai thấy tool.
- US-8: Là admin, tôi muốn thêm / bớt admin khác và đổi mật khẩu của mình để không phụ thuộc vào một người.
- US-9: Là nhân viên dùng máy dùng chung, tôi muốn hệ thống tự thoát khi tôi bỏ đi và có nút "Đổi người" để người sau không thấy tool của tôi.
- US-10: Là admin, tôi muốn thấy nhân viên / admin nào đã không còn trên Viindoo để dọn quyền cũ.

## Acceptance criteria

### Trang chính
- AC-1 (US-1, D2): Given tôi mở trang chính chưa nhập mã, When trang tải xong, Then thấy ngay lưới tool **công khai** đang bật, và ô nhập mã gồm tiền tố `SVN` cố định + ô 4 chữ số.
- AC-2 (US-1): Given Viindoo có nhân viên active mã `SVN0902`, When tôi nhập `0902` và xác nhận, Then lưới hiển thị tool đang bật thuộc công khai ∪ phòng ban của tôi ∪ gán riêng cho `SVN0902`, và hiển thị tên tôi.
- AC-3 (US-1): Given mã không tồn tại trên Viindoo (VD `9999`), When xác nhận, Then hiện "Nhân viên không tồn tại." ở ô mã (viền đỏ) và lưới vẫn chỉ có tool công khai.
- AC-4 (US-1): Given tôi nhập ký tự không phải số hoặc không đủ 4 chữ số, When xác nhận, Then báo lỗi định dạng ngay ở trình duyệt, không gọi Viindoo.
- AC-5 (US-1, D2): Given Viindoo không truy cập được, When tôi xác nhận mã, Then hiện thông báo "Không kiểm tra được mã, thử lại sau", tôi **không** được coi là đã nhận diện, và vẫn dùng được tool công khai.
- AC-6 (US-2, D8): Given tôi xem lưới, When hiển thị, Then tool chia thành từng khối theo nhóm (có tiêu đề nhóm); tool không có nhóm nằm trong khối "Khác"; trong nhóm sắp theo thứ tự admin đặt; mỗi tool có icon, màu, tên; tool tắt không hiện.
- AC-7 (US-2): Given tôi không có quyền với tool X, When lưới hiển thị, Then X không xuất hiện.
- AC-8 (US-3): Given lưới có nhiều tool, When tôi gõ "toa" vào ô tìm kiếm, Then lưới lọc tức thì chỉ còn tool có tên chứa "toa" (không phân biệt hoa thường và dấu tiếng Việt), chỉ trong tập tool tôi được xem, xuyên các nhóm.
- AC-9 (US-3): Given không tool nào khớp, When tìm, Then hiện "Không tìm thấy tool".
- AC-10 (US-4, D6): Given tôi thấy tool X, When bấm vào, Then URL của X mở ở **tab mới**, trang hub giữ nguyên.
- AC-11 (US-9, D1): Given tôi đã nhập mã, When thấy giao diện, Then luôn có nút "Đổi người" nổi bật; bấm vào thì xoá trạng thái nhận diện và lưới trở lại như AC-1.
- AC-12 (US-1, D15): Given mã `SVN0892` trùng nhiều bản ghi trên Viindoo, When nhập, Then hệ thống chọn đúng một bản ghi theo Quy tắc nghiệp vụ #2 và không lỗi.
- AC-13 (US-9, D1): Given tôi đã nhập mã và trang chính đang mở, When **10 phút liên tục không có thao tác** (bấm, gõ phím, chạm, cuộn, di chuột), Then hệ thống tự xoá trạng thái nhận diện, lưới trở về chỉ tool công khai và hiện thông báo "Đã tự thoát do không thao tác"; bất kỳ thao tác nào trước mốc 10 phút đều đặt lại bộ đếm.
- AC-14 (US-9, D1): Given tôi đã nhập mã lúc T0, When hub kiểm tra trạng thái nhận diện (khi tải trang / mở lại hub / quay lại tab), Then tôi chỉ được coi là **đã nhận diện** khi **cả hai** điều kiện cùng đúng: (a) chưa quá **12 giờ** kể từ T0, **và** (b) chưa quá **10 phút** không thao tác trên hub kể từ thao tác cuối. Nếu một trong hai điều kiện sai thì trạng thái nhận diện bị xoá và tôi phải nhập lại mã. Đóng rồi mở lại trình duyệt vẫn áp dụng đúng hai điều kiện này.
- AC-15 (US-9, D1): Given trạng thái đã tự thoát (AC-13) hoặc hết hạn (AC-14), When tôi tải lại trang hoặc mở lại hub, Then tôi không thấy tool theo phòng ban / cá nhân nữa cho đến khi nhập lại mã.

### Trang admin
- AC-16 (US-5): Given tôi chưa đăng nhập, When truy cập bất kỳ trang admin nào, Then bị chuyển sang trang đăng nhập admin.
- AC-17 (US-5, D3): Given mã NV nằm trong danh sách admin (super admin trong `appsettings.json` hoặc admin trong DB) và mật khẩu đúng, When đăng nhập, Then vào được trang admin.
- AC-18 (US-5): Given mã không phải admin **hoặc** sai mật khẩu, When đăng nhập, Then báo "Sai mã hoặc mật khẩu" (cùng một thông báo cho cả hai trường hợp) và không vào được.
- AC-19 (US-5): Given nhập sai mật khẩu liên tiếp N lần, When thử tiếp, Then bị khoá tạm thời (N và thời gian khoá: xem NFR).
- AC-20 (US-6): Given tôi là admin, When tạo tool với tên, URL hợp lệ, icon Tabler, màu, nhóm (tuỳ chọn), thứ tự, trạng thái, Then tool được lưu và xuất hiện đúng trên trang chính của người có quyền.
- AC-21 (US-6, D7): Given form tạo/sửa tool, When chọn icon, Then chỉ chọn được từ bộ icon Tabler và màu từ bảng màu cố định kiểu Odoo; không có chức năng upload ảnh.
- AC-22 (US-6): Given form tạo/sửa tool, When để trống tên hoặc URL không hợp lệ (không phải `http://` / `https://`), Then báo lỗi và không lưu.
- AC-23 (US-6, D8): Given form tool, When nhập nhóm, Then nhóm là text tự do; để trống thì tool vào "Khác". *(Làm rõ: nhóm được so sánh sau khi cắt khoảng trắng đầu/cuối, **không phân biệt hoa thường** nhưng **phân biệt dấu**; xem PM-5.)*
- AC-24 (US-6): Given tool X đang bật, When admin tắt, Then X biến mất khỏi trang chính của mọi người ở lần tải kế tiếp; dữ liệu và phân quyền của X vẫn giữ.
- AC-25 (US-6): Given tool X, When admin xoá, Then hiện xác nhận; sau khi xác nhận X và quyền gán cho X bị xoá.
- AC-26 (US-6): Given nhiều tool, When admin đổi thứ tự, Then trang chính hiển thị theo thứ tự mới.
- AC-27 (US-7): Given tool X, When admin chọn "Công khai", Then mọi người thấy X kể cả khi chưa nhập mã.
- AC-28 (US-7, D10): Given X gán cho phòng ban "Sản xuất" (danh sách phòng ban đọc từ Viindoo), When nhân viên thuộc đúng phòng ban đó vào hub, Then thấy X; nhân viên phòng ban khác thì không, **kể cả phòng ban con của "Sản xuất"** (không kế thừa).
- AC-29 (US-7): Given X gán cho mã `SVN0902`, When `SVN0902` vào hub, Then thấy X; mã khác không.
- AC-30 (US-7): Given nhân viên vừa thuộc phòng ban được gán vừa được gán cá nhân cho X, When vào hub, Then X chỉ hiện **một lần**.
- AC-31 (US-7): Given tool vừa không công khai vừa chưa gán ai, When xem ở trang chính, Then không ai thấy; admin thấy cảnh báo "chưa gán cho ai" ở danh sách quản trị.
- AC-32 (US-7): Given admin nhập mã NV để gán cá nhân, When mã không tồn tại / không active trên Viindoo, Then báo lỗi và không lưu.
- AC-33 (US-8, D12): Given tôi là admin bất kỳ (không chỉ super admin), When thêm mã NV hợp lệ làm admin kèm mật khẩu khởi tạo, Then người đó đăng nhập admin được; mật khẩu lưu dạng hash trong DB.
- AC-34 (US-8, D12): Given tôi là admin, When xoá một admin khác (không phải super admin), Then người đó không đăng nhập admin được nữa và phiên đang mở của họ bị vô hiệu ở yêu cầu kế tiếp.
- AC-35 (US-8, D12): Given tôi là admin, When cố xoá **chính mình**, Then bị từ chối (nút ẩn hoặc báo lỗi).
- AC-36 (US-8, D12, D3): Given một admin là super admin (khai trong `appsettings.json`), When bất kỳ admin nào cố xoá qua giao diện, Then bị từ chối; super admin hiển thị trong danh sách với nhãn "Super admin (config)".
- AC-37 (US-8): Given admin lưu trong DB đã đăng nhập, When đổi mật khẩu (nhập mật khẩu cũ + mật khẩu mới), Then đăng nhập lần sau dùng mật khẩu mới.
- AC-38 (US-8, D3): Given super admin, When đăng nhập, Then xác thực bằng mã NV + mật khẩu khai trong `appsettings.json`; **không có luồng "đặt mật khẩu lần đầu"** và không có chức năng đổi mật khẩu super admin trên giao diện (muốn đổi thì sửa config trên server).
- AC-39 (US-8, D3): Given một mã NV vừa là super admin trong config vừa có bản ghi admin trong DB, When đăng nhập, Then chỉ dùng mật khẩu trong config (config ưu tiên) và danh sách chỉ hiển thị một dòng.
- AC-40 (US-10, D11): Given admin đang vào màn quản trị, When màn tải danh sách (quyền cá nhân, danh sách admin) và Viindoo đọc được, Then mỗi mã NV không còn tồn tại / không còn active trên Viindoo được đánh dấu rõ "không còn trên Viindoo".
- AC-41 (US-10, D11): Given mã `SVN0100` đã bị đánh dấu "không còn trên Viindoo" và còn quyền cá nhân với tool X, When `SVN0100` nhập mã ở trang chính, Then báo "Nhân viên không tồn tại." (không nhận diện), quyền cũ **không có tác dụng** nhưng bản ghi quyền vẫn còn trong DB. *(Làm rõ: do cache dữ liệu Viindoo trong bộ nhớ tối đa 1 giờ, một NV vừa nghỉ việc có thể còn nhập mã được tối đa 1 giờ sau khi bị lưu trữ trên Viindoo — xem Quyết định mặc định PM-3.)*
- AC-42 (US-10, D11): Given mã bị đánh dấu "không còn trên Viindoo", When admin chọn xoá quyền đó, Then bản ghi bị xoá; hệ thống **không tự xoá** quyền.
- AC-43 (US-10, D11): Given Viindoo không đọc được khi admin vào màn quản trị, When màn tải, Then hiện cảnh báo "Không kiểm tra được trạng thái nhân viên" và **không** gắn nhãn "không còn trên Viindoo" cho bất kỳ mã nào (tránh đánh dấu nhầm).
- AC-44 (US-5, D14): Given tôi ở màn quản trị phân quyền tool, When xem form / danh sách, Then luôn có ghi chú rõ: "Phân quyền chỉ quyết định hiển thị link trong hub, không chặn truy cập trực tiếp vào trang của tool."
- AC-45 (US-5): Given admin đã đăng nhập, When bấm đăng xuất, Then cookie phiên admin bị xoá ở trình duyệt đó và vào lại trang admin phải đăng nhập. *(Làm rõ: đăng xuất **chỉ xoá cookie**; không có danh sách thu hồi phía server — xem PM-4.)*
- AC-46 (US-5, US-10, D11, G5): Given một admin lưu trong DB mà mã NV đã bị Viindoo xác định là không còn hợp lệ (không tồn tại hoặc không active), When Viindoo **đọc được** và admin đó đăng nhập (đúng mã, đúng mật khẩu), Then bị từ chối với cùng thông báo "Sai mã hoặc mật khẩu" (AC-18) và không vào được; bản ghi admin vẫn còn trong DB để admin khác dọn (AC-40, AC-42).
- AC-47 (US-5, D3, G5): Given Viindoo **không đọc được** (lỗi / quá thời gian / trả lỗi), When admin trong DB đăng nhập đúng mã và mật khẩu, Then **không** áp dụng kiểm tra "còn active" và vẫn đăng nhập được (tránh khoá admin khi Viindoo gián đoạn).
- AC-48 (US-5, D3, G5): Given tôi là super admin (khai trong `appsettings.json`), When đăng nhập đúng mật khẩu, Then **luôn** đăng nhập được, bất kể Viindoo đọc được hay không và bất kể mã đó còn active trên Viindoo hay không.
- AC-49 (US-1, US-9, D1; *PM chốt mặc định, user có thể đổi*): Given đang có người A được nhận diện trên máy (cookie / trạng thái nhận diện còn hiệu lực), When **bất kỳ ai** gửi một lần nhập mã lên hệ thống ở trang chính — dù mã **đúng** (B), mã **không tồn tại**, mã **bị khoá** do throttle (D18), hay **Viindoo lỗi** (AC-5) — Then nhận diện của A bị **xoá ngay** khi lần nhập mã được xử lý, trước khi hiển thị kết quả. Kết quả: nếu mã đúng thì máy được nhận diện là B (bắt đầu lại 12 giờ / 10 phút theo AC-14, không cộng dồn từ A); nếu mã sai / bị khoá / Viindoo lỗi thì máy ở trạng thái **chưa nhận diện** (chỉ thấy tool công khai) và **không** còn giữ A.

## Quy tắc nghiệp vụ & dữ liệu
1. **Mã nhân viên**: dạng `SVN` + đúng 4 chữ số. Nguồn xác thực là Viindoo `hr.employee`, **chỉ đọc**; mọi query có `limit`.
2. **Cách lấy mã trên Viindoo (D15, theo quy tắc toast-sigma)**: mã nằm ở Thẻ (`hr.employee.category`); thẻ sai dạng bị bỏ; thẻ có dấu cách (`SVN 0886`) bỏ dấu cách; mã trùng nhiều bản ghi thì lấy bản ghi `__last_update` mới nhất, bằng nhau lấy id nhỏ nhất. Công nhân chưa có thẻ đúng dạng bị coi là "không tồn tại" (cần HR bổ sung thẻ trên Viindoo).
3. **Nhân viên hợp lệ (D11)**: chỉ nhân viên **đang active** trên Viindoo. Quyền cá nhân và quyền admin gán cho mã không còn hợp lệ vẫn nằm trong DB nhưng không có tác dụng; màn admin đánh dấu "không còn trên Viindoo"; chỉ admin mới dọn.
4. **Phòng ban (D10)** lấy từ Viindoo (phòng ban của nhân viên). Hub không quản lý danh sách phòng ban. Gán cho phòng ban cha **không** tự bao phòng ban con; admin tick từng phòng ban.
5. **Quyền xem** = công khai ∪ phòng ban ∪ cá nhân. Chỉ tool **đang bật** mới hiển thị. Không có quyền "cấm" (deny) trong v1.
6. **Phiên nhân viên (D1)**: nhớ tối đa 12 giờ kể từ lúc nhập mã; tự thoát sau 10 phút không thao tác; luôn có nút "Đổi người". Mọi lần nhập mã đều xoá nhận diện của người trước (xem #12). v1 chỉ cần mã NV (D5).
7. **Dữ liệu tool**: tên (bắt buộc), URL (bắt buộc, `http`/`https`), icon (Tabler), màu (bảng cố định), nhóm (text tự do, tuỳ chọn), thứ tự (số), bật/tắt, chế độ quyền. Mở ở tab mới (D6).
8. **Admin (D3, D12)**: super admin khai mã NV + mật khẩu trong `appsettings.json` (file gitignore, D4); admin khác lưu hash mật khẩu trong DB. **Mọi admin đều được thêm / xoá admin khác**; không ai xoá được chính mình; super admin không xoá được qua giao diện. Thêm admin mới chỉ chấp nhận mã hợp lệ trên Viindoo.
9. **Không lưu danh sách nhân viên** của Viindoo trong DB hub (chỉ lưu mã NV đã được gán quyền / là admin); tên, phòng ban lấy từ Viindoo lúc cần (có thể cache ngắn hạn trong bộ nhớ).
10. **Bảo mật (D14)**: hub chỉ ẩn / hiện link; ai biết URL của tool vẫn truy cập trực tiếp được nếu tool đích không tự kiểm soát. Mã NV không phải bí mật, nên trang chính chỉ phục vụ tiện lợi, không phải bảo mật. Màn admin phải ghi rõ (AC-44).
11. **Không ghi log mở tool (D9)** ở v1.
12. **Nhập mã luôn xoá nhận diện người trước (AC-49; PM chốt mặc định, user có thể đổi)**: trên trang chính, mỗi lần gửi mã (đúng, sai, bị khoá, Viindoo lỗi) đều xoá nhận diện hiện có trước khi xử lý. Lý do: an toàn cho máy dùng chung — người sau thử mã sai, bị khoá hay gặp lỗi Viindoo cũng không được ngồi trên quyền của người trước. Nhận diện mới chỉ có khi mã đúng. Lỗi định dạng bị chặn ở trình duyệt (AC-4, chưa gửi lên hệ thống) **chưa tính** là một lần nhập mã nên không xoá nhận diện (nút "Đổi người" luôn dùng được để xoá chủ động).

## Yêu cầu phi chức năng
- **Bảo mật**: mật khẩu admin trong DB băm bằng thuật toán băm mật khẩu chuẩn có salt (Tech Lead chọn); cookie admin chống giả mạo; form chống CSRF; không log mật khẩu; **không commit secret** — `appsettings.json` nằm trong `.gitignore`, repo chỉ có `appsettings.example.json` không chứa secret (D4).
- **Mở rộng đăng nhập NV (D5)**: logic xác thực nhân viên phải gom về một chỗ để sau này thêm mật khẩu cho nhân viên mà không ảnh hưởng lớn tới phần còn lại. (Cách thiết kế do Tech Lead quyết.)
- **Chống dò mã / dò mật khẩu admin**: đề xuất khoá tạm 5 phút sau 5 lần sai (theo IP + mã); giá trị cụ thể do user duyệt cùng spec (chưa có trong D1–D15).
- **Hiệu năng**: trang chính hiển thị lưới ≤ 2 giây sau khi nhập mã (khi Viindoo bình thường); tìm kiếm lọc tức thì ở trình duyệt; dữ liệu nhân viên Viindoo có thể cache bộ nhớ (toast-sigma dùng 1 giờ).
- **Chịu lỗi (D2)**: Viindoo lỗi không làm sập trang chính; tool công khai vẫn xem được.
- **i18n**: giao diện tiếng Việt; tìm kiếm bỏ dấu tiếng Việt.
- **Responsive**: dùng được trên điện thoại / tablet / máy tính ở xưởng.
- **Ràng buộc kỹ thuật đã chốt** (CLAUDE.md mục 8, D13; ghi lại để nhất quán): ASP.NET Core 8 MVC, Vuexy, EF Core + SQL Server, project `SigmaHub.Web` / `SigmaHub.Tests`, tiền tố bảng `Hub_`.

## Quyết định đã chốt
Nguồn: `.team/decisions.md` (2026-11-28). Đối chiếu với các câu hỏi mở ở v1:

| Câu hỏi v1 | Quyết định | Áp dụng ở |
|---|---|---|
| #1, #2 Nhớ mã / máy dùng chung | D1: nhớ tối đa 12 giờ, tự thoát sau 10 phút không thao tác, nút "Đổi người" nổi bật | US-9, AC-11, AC-13–AC-15, QT #6 |
| #3 Tab mới hay cùng tab | D6: tab mới | AC-10 |
| #4 Nhóm tool | D8: text tự do, lưới theo nhóm, không nhóm → "Khác" | AC-6, AC-23 |
| #5 Log mở tool | D9: không log ở v1 | QT #11, ngoài phạm vi |
| #6 Icon | D7: Tabler + bảng màu cố định kiểu Odoo, không upload | AC-21 |
| #7 Nhân viên nghỉ việc | D11: chỉ NV active hợp lệ; quyền cũ giữ nhưng vô hiệu; đánh dấu để admin dọn | US-10, AC-40–AC-43, QT #3 |
| #8 Hub chỉ ẩn link | D14: chấp nhận; màn admin ghi rõ | AC-44, QT #10 |
| #9 Tool công khai khi chưa nhập mã | D2: thấy ngay | AC-1, AC-27 |
| #10 Viindoo lỗi | D2: vẫn dùng tool công khai + thông báo "không kiểm tra được mã, thử lại sau" | AC-5, AC-43 |
| #11 Mật khẩu super admin lần đầu | D3: khai mã NV + mật khẩu trong `appsettings.json` (gitignore, D4); **không có luồng đặt mật khẩu lần đầu** | AC-38, AC-39, QT #8 |
| #12 Nguồn mã NV | D15: Thẻ, theo quy tắc toast-sigma | AC-12, QT #2 |
| #13 Phòng ban phân cấp | D10: không kế thừa | AC-28, QT #4 |
| #14 Xem thử với tư cách | **Ngoài phạm vi v1** (chỉ đạo PM) | Ngoài phạm vi |
| (mới) Quản lý admin | D12: mọi admin thêm/xoá admin; không xoá chính mình; super admin không xoá được | AC-33–AC-36 |
| (mới) Đăng nhập NV | D5: v1 chỉ mã NV; thiết kế dễ thêm mật khẩu | NFR |
| (mới) Đặt tên / repo | D4, D13 | NFR, ràng buộc kỹ thuật |

## Giả định còn lại
- G1: Trang chính không có mật khẩu NV (D5).
- G2: Mỗi tool một URL; không truyền danh tính sang tool đích.
- G3: Quy mô nhỏ (vài chục tool, vài trăm nhân viên); không phân trang.
- G4: Tìm kiếm chỉ theo tên tool.
- G5: *(đã chuyển thành AC-46, AC-47, AC-48)*.
- G6: *(đã user chốt: D18)* — admin sai 5 lần theo (IP, mã) thì khoá 5 phút; `/enter` 20 lần mã không tồn tại theo IP trong 5 phút thì khoá 2 phút; mã đúng không bị tính.
- G7: *(xem PM-1)*.

## Quyết định mặc định (v1.2)
Các mục dưới đây **PM chốt mặc định, user có thể đổi**. Chúng chỉ làm rõ hành vi, không đổi phạm vi đã duyệt ở GATE 1.

| # | Chủ đề (câu hỏi QA) | Quyết định mặc định | Liên quan |
|---|---|---|---|
| PM-1 | G7 — dùng tool ở tab khác (Q3) | Bộ đếm 10 phút **chỉ tính thao tác trên tab hub**. Làm việc ở tab tool đích hơn 10 phút thì khi quay lại hub sẽ phải nhập lại mã. **Chấp nhận**. (Tool công khai vẫn dùng được; chỉ mất nhận diện.) | AC-13, AC-14 |
| PM-2 | Nhiều tab hub trên cùng trình duyệt (Q4) | Các tab **dùng chung một cookie/trạng thái nhận diện**. Một tab hết hạn / tự thoát / bấm "Đổi người" thì trạng thái bị xoá cho **mọi tab hub** cùng trình duyệt; tab còn lại phát hiện ở lần kiểm tra kế tiếp. Thao tác ở tab nào cũng đặt lại bộ đếm chung. | AC-11, AC-13, AC-15 |
| PM-3 | Cache Viindoo vs NV nghỉ việc (Q10) | Dữ liệu nhân viên Viindoo được cache bộ nhớ **tối đa 1 giờ**, nên NV vừa nghỉ việc có thể còn nhập mã được **tối đa 1 giờ**; sau đó báo "Nhân viên không tồn tại." Chấp nhận. | AC-41 |
| PM-4 | Đăng xuất admin (Q6) | Đăng xuất **chỉ xoá cookie** ở trình duyệt hiện tại. Cookie cũ (nếu ai đó đã chép) vẫn dùng được đến khi hết hạn; không có thu hồi phía server. Chấp nhận cho v1. (Riêng admin bị xoá khỏi danh sách vẫn bị vô hiệu theo AC-34.) | AC-34, AC-45 |
| PM-5 | Nhóm khác hoa thường / dấu (Q7) | Nhóm **gộp theo chuỗi đã cắt khoảng trắng đầu/cuối, so sánh không phân biệt hoa thường** (`sản xuất` và `Sản xuất` là một khối). **Phân biệt dấu** (`San xuat` khác `Sản xuất`). Tên hiển thị lấy theo bản ghi có thứ tự nhỏ nhất trong nhóm. Nhóm do admin nhập trùng chữ "Khác" (không phân biệt hoa thường) được gộp chung với khối "Khác" mặc định. | AC-6, AC-23 |
| PM-6 | `X-Forwarded-For` (Q5) | **Không tin** `X-Forwarded-For`; throttle (D18) dùng IP kết nối trực tiếp (`RemoteIpAddress`). Triển khai trực tiếp trên IIS, không qua proxy. Hệ quả: nếu cả xưởng dùng chung một IP NAT thì throttle `/enter` tính chung cho cả IP đó (đã nằm trong test thủ công của QA). | AC-19, D18 |
| PM-7 | Nhập mã xoá nhận diện (T-104 finding 4) | Mọi lần nhập mã gửi lên hệ thống — đúng, sai, bị khoá, Viindoo lỗi — đều xoá nhận diện của người trước; chi tiết AC-49, quy tắc nghiệp vụ #12. Lỗi định dạng ở trình duyệt (AC-4) không tính. | AC-49, AC-3, AC-5, AC-4 |

### BA làm rõ thêm cho các câu QA hỏi BA (PM xác nhận)
Suy ra trực tiếp từ AC/quyết định đã duyệt, không thêm nghiệp vụ mới; nếu PM / user muốn khác thì báo.
- **Q2 (NV có 2 thẻ `SVN` hợp lệ khác nhau)**: D15/toast-sigma chỉ quy định mã **trùng giữa nhiều bản ghi**. Với một NV có nhiều thẻ hợp lệ, hiểu theo hướng tra cứu theo mã: **mỗi mã hợp lệ đều dẫn tới NV đó** (nhập mã nào cũng nhận diện được cùng một người). Quy tắc này chưa có trong D15 → *đề nghị PM xác nhận với user nếu cần.*
- **Q8 (tool đã tắt và chưa gán)**: cảnh báo "chưa gán cho ai" ở danh sách quản trị hiện cho **mọi tool không công khai và chưa gán ai, bất kể đang bật hay tắt** (tool tắt vẫn được đánh cảnh báo vì có thể bật lại sau).
- **Q9 (AC-32 vs AC-42)**: kiểm tra "mã tồn tại và active trên Viindoo" **chỉ áp dụng cho mã được thêm mới** ở lần lưu đó. Lưu lại quyền của tool có chứa mã cũ đã không còn trên Viindoo **không bị chặn** (vì quyền cũ phải giữ lại cho đến khi admin dọn, AC-42).
- **Q11 (Viindoo trả danh sách rỗng, không lỗi)**: coi như **lỗi / không tin cậy** → áp dụng AC-43 (cảnh báo, không đánh dấu hàng loạt "không còn trên Viindoo"). *Tech Lead hiện thực.*
- **Q12 (mã super admin có thêm bản ghi DB)**: danh sách chỉ hiện **một dòng** "Super admin (config)" (AC-39) nên bản ghi DB trùng **không xoá riêng được qua giao diện** (AC-36 áp dụng). Muốn bỏ thì xoá trực tiếp trong DB.

### Ghi chú tài liệu
- **Q13 (publish appsettings)**: D17 chốt `appsettings.json` được publish theo app (vẫn gitignore, vẫn commit `appsettings.example.json`). Tech Lead đã sửa tài liệu liên quan ở T-003; REQ không cần đổi nội dung, chỉ ghi chú.
- Q1 (Playwright) và Q5/Q6/Q11 phần kỹ thuật thuộc Tech Lead / PM; BA không quyết.
