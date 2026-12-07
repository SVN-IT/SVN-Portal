# TP-REQ-001: Test plan cho sigma-tools-hub v1

- Task: T-004 (v1.0), T-006 (v1.1) · Tác giả: qa · Ngày: 2026-11-28
- Phiên bản: **v1.1**, khớp `REQ-001` **v1.2** (48 AC: AC-14 viết lại, AC-46..48 mới, quyết định PM-1..PM-6). Thay đổi so với v1.0 ghi ở mục 9.
- Căn cứ: `REQ-001-tools-hub.md` v1.2 (đã duyệt GATE 1 ở v1.1), `docs/architecture/overview.md` v1.1 + ADR-001..005 (GATE 2), `.team/decisions.md` (D1–D19), bảng task T-101..T-110 trong `.team/reports/T-002-techlead.md`.
- Trạng thái: kế hoạch. Kết quả thực thi ghi ở `.team/reports/T-1xx-qa.md` của từng task. Đã thực thi: **T-101** (xem `.team/reports/T-101-qa.md`: TC-X.5, X.6, X.23, X.24, TC-16.5 PASS).
- Nguyên tắc: test dựa trên AC, không dựa trên cách code chạy. Khi code lệch AC thì ghi BUG, không sửa test cho khớp code.

## 1. Quy ước

### 1.1 Loại test
| Ký hiệu | Loại | Ai viết | Chạy ở đâu |
|---|---|---|---|
| U | unit | Dev (QA chỉ bổ sung khi thiếu, có ghi trong report) | `tests/SigmaHub.Tests`, `dotnet test` |
| I | integration (`WebApplicationFactory` + `ViindooStub` + SQLite file tạm) | QA (Dev đã có một phần, QA bổ sung theo bảng dưới) | `dotnet test` |
| E | trình duyệt (hành vi JS: timer, tìm kiếm, tab mới, SweetAlert, Select2). **Hiện chạy thủ công**, xem 1.3 | QA | Trình duyệt thật |
| M | manual trên máy thật | QA | Mục 6 |

Mức: **H** = happy path, **E** = edge, **N** = negative.

### 1.2 Mã test case
`TC-<số AC>.<thứ tự>` (ví dụ `TC-13.2` thuộc AC-13). Test không gắn AC mà gắn quyết định/NFR/giả định dùng `TC-X.<n>` (mục 5). Tên hàm test xUnit theo conventions: `<Hành_vi>_<kết_quả>`.

### 1.3 Test trình duyệt: giữ ở dạng manual (quyết định PM, Q1 đã đóng)
Playwright **chưa được duyệt**. Mọi TC loại **E** (hành vi JS: AC-1 phần ô nhập, AC-4 client, AC-8, AC-9, AC-10, AC-13, AC-21, AC-25 …) được chạy **thủ công** trên trình duyệt thật theo bước trong bảng, ghi kết quả vào report là "manual". Không viết project e2e. Ghi chú liên quan:
- TC dùng "giả lập đồng hồ" (TC-13.1, 13.3, 13.4, 13.8) khi chạy thủ công thì dùng DevTools (Console, `Date.now` override hoặc chỉnh đồng hồ máy test) hoặc rút gọn bằng M-01; phần **server** của timer vẫn tự động được ở loại I (TC-13.6, 13.7, 14.x với `HubClock` giả).
- Các TC E mà bước "đợi 10 phút / 12 giờ" quá dài được ưu tiên chạy ở M-01/M-02, phần còn lại dựa vào TC loại I.
- Nếu sau này Playwright được duyệt, chỉ cần chuyển loại E sang tự động, không đổi ID.

### 1.4 Dữ liệu chuẩn (`ViindooStub`, dùng cho U/I/E; chỉ là dữ liệu giả, không phải dữ liệu thật)
| Mã | Tình huống |
|---|---|
| `SVN0902` | active, phòng ban **Sản xuất** (id 10) |
| `SVN0903` | active, phòng ban **Kho** (id 20) |
| `SVN0904` | active, **không có phòng ban** (`department_id` = false) |
| `SVN0905` | active, phòng ban **Lắp ráp** (id 11) là **con** của Sản xuất |
| `SVN0886` | thẻ trên Viindoo là `SVN 0886` (có dấu cách) |
| `SVN0892` | 2 bản ghi `hr.employee` cùng mã, `__last_update` khác nhau; 1 cặp khác bằng `__last_update`, id khác nhau |
| `SVN0100` | từng có quyền cá nhân trong DB hub, nay **không còn active** (vắng trong stub) |
| `SVN0001` | super admin (khai bằng `UseSetting`), mật khẩu test |
| `SVN0010`, `SVN0011` | admin lưu trong DB |
| thẻ rác | `ABC123`, `SVN12`, `svn0001x`, trong `hr.employee.category` (phải bị bỏ) |
| `9999` | không tồn tại |

Tool mẫu: A công khai (nhóm "Văn phòng"), B công khai không nhóm, C gán phòng ban Sản xuất, D gán cá nhân SVN0902, E tắt, F không công khai và chưa gán, G vừa gán phòng ban Sản xuất vừa gán cá nhân SVN0902.
Chế độ lỗi của stub: `Available=false` để mô phỏng Viindoo sập.

## 2. Test case theo AC

Cột "Task" là task triển khai (T-10x) mà test này kiểm tra.

### 2.1 Trang chính (AC-1 → AC-15)

| TC | AC | Task | Loại | H/E/N | Bước | Kết quả mong đợi |
|---|---|---|---|---|---|---|
| TC-01.1 | AC-1 | T-105 | I | H | `GET /` không cookie, DB có tool A, B (công khai bật), C, D, E, F | 200. Lưới có A, B; không có C, D, E, F. Có form mã |
| TC-01.2 | AC-1 | T-105 | E | H | Mở `/` ở trình duyệt mới | Thấy lưới công khai ngay, không cần thao tác. Ô mã gồm tiền tố `SVN` **không sửa được** + 1 ô nhập 4 chữ số |
| TC-01.3 | AC-1 | T-105 | I | E | `GET /` khi DB không có tool nào công khai | 200, không lỗi, lưới trống (hoặc thông báo trống), form mã vẫn có |
| TC-01.4 | AC-1 | T-105 | I | E | `GET /` khi Viindoo ở chế độ lỗi, không cookie | 200, vẫn có tool công khai (không gọi Viindoo khi Anonymous) |
| TC-02.1 | AC-2 | T-104, T-105 | I | H | `POST /enter` `0902` (kèm antiforgery) → follow redirect `/` | Lưới có A, B, C, D, G; không có E, F. Hiển thị tên NV và `SVN0902` |
| TC-02.2 | AC-2 | T-105 | U | H | `ToolVisibility` với các tổ hợp: công khai × phòng ban × cá nhân × bật/tắt | Đúng công thức công khai ∪ phòng ban ∪ cá nhân, chỉ tool bật |
| TC-02.3 | AC-2 | T-104 | I | E | Nhập `SVN0886` (thẻ có dấu cách) | Nhận diện thành công |
| TC-02.4 | AC-2 | T-104 | I | E | Nhập `0904` (NV không có phòng ban) | Nhận diện; chỉ thấy công khai + gán cá nhân; không lỗi null |
| TC-02.5 | AC-2 | T-104 | I | E | Nhập `00902` / `902` / `09021` / `０９０２` (full-width) / `09a2` ở server (bỏ qua client) | `InvalidFormat`, không gọi Viindoo. **Ghi nhận ở T-104:** `EmployeeAuth.NormalizeCode` cố ý bỏ mọi khoảng trắng và chấp nhận tiền tố `SVN`, nên ` 0902 `, `09 02`, `svn0902` được coi là hợp lệ (Tech Lead chấp nhận, client vẫn chặn ở `pattern=\d{4}`). Không ghi bug; nếu BA muốn AC-4 chặt hơn thì đổi TC |
| TC-03.1 | AC-3 | T-104 | I | N | `POST /enter` `9999` | Redirect `/`, thông báo đúng chữ "Nhân viên không tồn tại." ở ô mã; không có cookie NV; lưới chỉ công khai |
| TC-03.2 | AC-3 | T-105 | E | N | Nhập `9999` trên trình duyệt | Ô mã viền đỏ, có chữ "Nhân viên không tồn tại.", lưới chỉ công khai |
| TC-03.3 | AC-3 | T-104 | I | N | Nhập mã thuộc thẻ rác (`SVN12`) hoặc NV chỉ có thẻ sai dạng | Cùng kết quả "không tồn tại", không lỗi 500 |
| TC-04.1 | AC-4 | T-105 | E | N | Gõ `12`, `abcd`, `12a4`, `12345`, để trống rồi bấm xác nhận | Báo lỗi định dạng ngay trên trình duyệt, **không có request** `POST /enter` (xem tab Network), stub ghi 0 lần gọi |
| TC-04.2 | AC-4 | T-104 | I | N | `POST /enter` thẳng với `12`, `abcd`, rỗng, `<script>` | `InvalidFormat`; stub **0 lần gọi** Viindoo; không 500 |
| TC-04.3 | AC-4 | T-105 | E | E | Dán `0902` có khoảng trắng đầu/cuối, hoặc `０９０２` (số full-width) | Hành vi nhất quán: hoặc chuẩn hoá hợp lệ hoặc báo lỗi định dạng; không gửi lên server giá trị sai. (Ghi lại thực tế; nếu mơ hồ thì hỏi BA) |
| TC-05.1 | AC-5 | T-104 | I | N | Stub chế độ lỗi; `POST /enter` `0902` | Thông báo đúng chữ "Không kiểm tra được mã, thử lại sau"; **không** có phiên nhận diện (không thấy tool C, D); thấy tool công khai |
| TC-05.2 | AC-5 | T-104 | I | E | Sau TC-05.1 stub hồi phục (sau khi hết 1 phút unavailable), `POST /enter` lại | Nhận diện thành công |
| TC-05.3 | AC-5 | T-104 | I | E | Đang có phiên hợp lệ, stub chuyển sang lỗi, `GET /` | Anonymous + cảnh báo; công khai vẫn hiện; **cookie giữ** (tải lại khi hồi phục thì nhận diện lại) |
| TC-05.4 | AC-5 | T-104 | I | N | Stub lỗi giữa chừng (timeout, HTTP 500, JSON sai) | Không 500 ở trang chính; cùng thông báo |
| TC-06.1 | AC-6 | T-105 | I | H | Tool: A (nhóm Văn phòng, order 2), A2 (Văn phòng, order 1), B (không nhóm), C (nhóm Sản xuất). `GET /` đã nhận diện | HTML chia khối theo nhóm có tiêu đề; trong nhóm A2 trước A; B nằm trong khối "Khác" **cuối cùng**; nhóm xếp theo tên (theo overview §5) |
| TC-06.2 | AC-6 | T-105 | I | H | Mỗi tool có icon, màu, tên | Có class `tabler-*` và `hub-color-*` đúng giá trị đã lưu, tên đúng |
| TC-06.3 | AC-6 | T-105 | I | E | Tool tắt (E) | Không hiện, kể cả khi công khai |
| TC-06.4 | AC-6 | T-105 | I | E | Cùng `SortOrder` | Thứ tự ổn định (theo Name theo overview) |
| TC-06.5 | AC-6 | T-105 | E | E | Tên tool 100 ký tự, tên có `<b>x</b>`, tiếng Việt có dấu | Không vỡ lưới; HTML bị encode, không render thành thẻ |
| TC-07.1 | AC-7 | T-105 | I | N | Nhận diện `SVN0903` (Kho) | Không thấy C (Sản xuất), D (cá nhân SVN0902), F |
| TC-07.2 | AC-7 | T-105 | I | N | Đã nhận diện, không có tool nào được xem ngoài công khai | Không lộ tên tool không có quyền trong HTML (xem nguồn trang, JSON nhúng, `data-*`) |
| TC-08.1 | AC-8 | T-105 | E | H | Lưới có tool "Toast", "Báo cáo tồn kho". Gõ `toa` | Lọc tức thì, chỉ còn "Toast"; các nhóm không còn tool bị ẩn tiêu đề |
| TC-08.2 | AC-8 | T-105 | E | E | Gõ `TOA`, `Toa`, `bao cao`, `báo cáo`, `BAO CAO`, `đ` / `d` với tool tên có "Đơn" | Khớp không phân biệt hoa thường và dấu; `đ`≡`d` |
| TC-08.3 | AC-8 | T-105 | E | E | Gõ giữa tên (`kho`), có khoảng trắng đầu/cuối, xoá hết ô | Khớp "chứa"; trim; xoá hết thì hiện lại toàn bộ |
| TC-08.4 | AC-8 | T-105 | E | N | Tool không có quyền (C với SVN0903) có tên chứa từ khoá | Không xuất hiện trong kết quả (tìm chỉ trong tập được xem) |
| TC-08.5 | AC-8 | T-105 | E | E | Gõ nhanh nhiều ký tự; gõ bằng Telex trên máy thật | Không trễ cảm nhận được; không giữ kết quả cũ. (Telex/IME: xem M-08) |
| TC-08.6 | AC-8 | T-105 | U | E | Hàm bỏ dấu (nếu tách ra): `Đ→D`, NFD, tổ hợp dấu, chuỗi rỗng, emoji | Đúng, không ném lỗi |
| TC-09.1 | AC-9 | T-105 | E | N | Gõ `zzzz` | Hiện đúng chữ "Không tìm thấy tool"; lưới trống |
| TC-09.2 | AC-9 | T-105 | E | E | Sau TC-09.1 xoá ô tìm | Thông báo biến mất, lưới hiện lại |
| TC-09.3 | AC-9 | T-105 | E | E | Gõ ký tự regex `(`, `.*`, `\` | Không lỗi JS; xem như chuỗi thường |
| TC-10.1 | AC-10 | T-105 | I | H | Kiểm HTML thẻ tool | Mỗi tool là `<a href=URL target="_blank" rel="noopener noreferrer">` đúng URL đã lưu |
| TC-10.2 | AC-10 | T-105 | E | H | Bấm 1 tool trên trình duyệt | Mở **tab mới**; tab hub giữ nguyên (trạng thái nhận diện, ô tìm kiếm còn) |
| TC-10.3 | AC-10 | T-105 | E | E | Ctrl/Cmd+click, chuột giữa, chạm trên mobile | Vẫn mở tab mới, không ném lỗi |
| TC-10.4 | AC-10 | T-105 | E | E | Đang ở tab tool đích > 10 phút rồi quay lại hub | Xem TC-13.5 / G7 |
| TC-11.1 | AC-11 | T-104, T-105 | I | H | Đã nhận diện, `GET /` | HTML có nút "Đổi người" nổi bật (button chính, không ẩn); chưa nhận diện thì không có nút |
| TC-11.2 | AC-11 | T-104 | I | H | `POST /leave` | Cookie NV bị xoá; `GET /` chỉ còn công khai, về trạng thái như AC-1 |
| TC-11.3 | AC-11 | T-104 | I | N | `POST /leave` thiếu antiforgery | 400 |
| TC-11.4 | AC-11 | T-104 | I | E | `POST /leave` khi chưa nhận diện | Không lỗi, redirect `/` |
| TC-11.5 | AC-11 | T-105 | E | H | Bấm "Đổi người" rồi nhập mã khác `0903` | Thấy tool của SVN0903, **không** còn dấu vết của SVN0902 (tên, tool) |
| TC-11.6 | AC-11 | T-105 | E | E | Mobile 360 px | Nút vẫn nhìn thấy và bấm được không cần cuộn ngang |
| TC-12.1 | AC-12 | T-103 | U | H | `EmployeeDirectory` với 2 bản ghi cùng mã `SVN0892`, `__last_update` khác | Chọn bản ghi mới nhất |
| TC-12.2 | AC-12 | T-103 | U | E | Bằng `__last_update` | Chọn id nhỏ nhất |
| TC-12.3 | AC-12 | T-103 | U | E | Thẻ sai dạng bị bỏ; `SVN 0886` → `SVN0886`; `svn0886` → hoa | Đúng quy tắc nghiệp vụ #2 |
| TC-12.4 | AC-12 | T-103, T-104 | I | H | `POST /enter` `0892` | Thành công, đúng tên & phòng ban của bản ghi được chọn, không 500 |
| TC-12.5 | AC-12 | T-103 | U | E | 1 NV có nhiều thẻ (1 đúng, 1 rác) | Thẻ rác bỏ, mã đúng nhận diện |
| TC-12.6 | AC-12, Q2 (BA, chờ PM/user xác nhận) | T-103 | U | E | 1 NV có 2 thẻ `SVN` hợp lệ khác nhau (`SVN0701`, `SVN0702`) | BA mặc định: **mỗi mã đều dẫn tới NV đó** (nhập mã nào cũng nhận diện cùng NV). Nếu user chốt khác thì sửa TC |
| TC-13.1 | AC-13 | T-105 | E | H | Đã nhận diện, **giả lập đồng hồ** (Playwright `Clock`) cho trôi 10 phút không thao tác | Tự `POST /leave`, tải lại, lưới chỉ công khai, thông báo "Đã tự thoát do không thao tác" |
| TC-13.2 | AC-13 | T-105 | E | E | Thao tác lần lượt: click, gõ phím, touch, scroll, mousemove ở phút 9:59 | Mỗi loại thao tác đặt lại bộ đếm; 10 phút sau thao tác cuối mới thoát (kiểm từng loại) |
| TC-13.3 | AC-13 | T-105 | E | E | Không thao tác 9:59 rồi thao tác | Chưa thoát. Mốc 10:00 chính xác tính từ thao tác cuối (±1s throttle) |
| TC-13.4 | AC-13 | T-105 | E | E | Tab ẩn (`visibilitychange`) 15 phút rồi hiện lại | Dựa trên mốc `Date.now()`, không tin timer bị treo: thoát ngay khi quay lại |
| TC-13.5 | AC-13, PM-1 | T-105 | M | E | Mở tool ở tab mới, làm việc 11 phút ở tab đó (không đụng tab hub), quay lại hub | **PM-1:** bộ đếm chỉ tính thao tác trên tab hub → hub đã tự thoát, phải nhập lại mã; tool công khai vẫn xem được. Làm việc ở tab tool 5 phút rồi quay lại thì còn nhận diện |
| TC-13.6 | AC-13 | T-104 | I | H | Đồng hồ `HubClock` giả: cookie tạo ở T, request ở T+10m01s không có `/touch` | Cookie hết hạn, `GET /` Anonymous |
| TC-13.7 | AC-13 | T-104 | I | E | Request ở T+9m59s (có `POST /touch`) rồi T+19m | `/touch` gia hạn: ở T+19m vẫn nhận diện; không `touch` thêm thì T+19m59s sau touch cuối đã quá 10 phút → hết |
| TC-13.8 | AC-13 | T-105 | E | E | Thao tác liên tục 30 phút (ví dụ gõ tìm kiếm mỗi 2 phút) | Không bị thoát (nhờ `/touch` ≤ 1 lần/2 phút); đếm số `POST /touch` ≤ 1 mỗi 2 phút |
| TC-13.9 | AC-13 | T-105 | E | N | `POST /touch` khi đã hết phiên | Không tái tạo phiên; không lỗi JS; trạng thái anonymous |
| TC-13.10 | AC-13, PM-2 | T-105 | E | E | Mở 2 tab hub cùng trình duyệt, thao tác liên tục ở tab 1 trong khi tab 2 idle | **PM-2:** các tab dùng chung cookie, **thao tác ở tab nào cũng đặt lại bộ đếm chung**. Nếu tab 2 idle mà tab 1 đang dùng thì không được làm mất phiên tab 1 (cần kiểm: tab 2 tự thoát sau 10 phút có xoá cookie khi tab 1 vừa thao tác không). Nếu tab 1 đang bị mất nhận diện do tab 2 thoát dù tab 1 vừa thao tác → ghi BUG major |
| TC-13.11 | PM-2 | T-105 | E | E | 2 tab hub đã nhận diện. Tab 1 bấm "Đổi người" | Tab 2 phát hiện ở lần kiểm tra kế tiếp (tải lại, `/touch`, hoặc quay lại tab) và về trạng thái chưa nhận diện; không hiện tool của người cũ khi thao tác tiếp |
| TC-13.12 | PM-2 | T-105 | E | E | 2 tab hub. Tab 1 tự thoát do idle | Tab 2 mất nhận diện ở lần kiểm tra kế tiếp, không lỗi JS |
| TC-14.1 | AC-14 | T-104 | I | H | Nhập mã ở T; request ở T+11h59m bằng `HubClock` giả, có touch đều | Vẫn nhận diện |
| TC-14.2 | AC-14 | T-104 | I | N | Như trên ở T+12h01m dù có thao tác liên tục | **Không** nhận diện (trần cứng 12 giờ), cookie bị xoá, phải nhập lại |
| TC-14.3 | AC-14 | T-104 | I | E | Biên đúng 12h00m00s | Hành vi xác định; ghi lại, chấp nhận ±1s. Không được "sống thêm" nhiều phút |
| TC-14.8 | AC-14 (v1.2) | T-104 | I | H | Bảng chân trị 2 điều kiện, mỗi dòng 1 test với `HubClock` giả: (a) <12h, <10 phút → nhận diện; (b) <12h, >10 phút → **không**; (c) >12h, <10 phút (vẫn thao tác) → **không**; (d) >12h, >10 phút → **không** | Chỉ (a) nhận diện. Mọi dòng "không" thì cookie bị xoá và phải nhập lại mã |
| TC-14.9 | AC-14 (v1.2) | T-104, T-105 | I, E | E | Kiểm tra tại 3 thời điểm đề cập trong AC: tải trang, mở lại hub, quay lại tab (focus/visibilitychange) | Mỗi thời điểm đều áp dụng đúng 2 điều kiện; quay lại tab sau idle >10 phút thì mất nhận diện ngay, không đợi tải lại |
| TC-14.10 | AC-14 (v1.2) | T-104 | I | E | Đóng và mở lại trình duyệt (gửi lại cookie persistent) ở T+9m và T+11m | T+9m còn; T+11m mất |
| TC-14.4 | AC-14 | T-104 | I | N | Chưa quá 12 giờ nhưng quá 10 phút không có request | Không nhận diện |
| TC-14.5 | AC-14 | T-104 | I | E | Cookie `IsPersistent`: giả lập "đóng rồi mở lại trình duyệt" (gửi lại cookie sau 5 phút) | Còn nhận diện; sau 11 phút thì không (hết 10 phút). Xem M-02 cho máy thật |
| TC-14.6 | AC-14 | T-104 | I | N | Sửa/giả mạo cookie (đổi claim `signin_at`, cắt ký tự) | Bị từ chối (Data Protection); Anonymous, không 500 |
| TC-14.7 | AC-14 | T-104 | I | E | Cookie của NV A gửi khi A đã nghỉ việc (stub bỏ A) | Cookie bị xoá, Anonymous, báo "Mã không còn hiệu lực" |
| TC-15.1 | AC-15 | T-104 | I | H | Sau TC-13.6 (hết 10 phút) `GET /` | Không thấy tool C, D; chỉ công khai |
| TC-15.2 | AC-15 | T-104 | I | H | Sau TC-14.2 (hết 12 giờ) `GET /` | Như trên; form nhập mã hiện |
| TC-15.3 | AC-15 | T-105 | E | H | Sau tự thoát: F5, mở `/` ở tab mới, back/forward | Không có tool theo phòng ban/cá nhân ở **mọi** trường hợp, kể cả trang lấy từ bfcache/back |
| TC-15.4 | AC-15 | T-105 | E | N | Sau tự thoát, bấm Back để xem trang cũ đã cache | Không thấy lại lưới của người cũ (ít nhất không tương tác được; nếu thấy trang cũ trong bfcache thì ghi BUG minor/major tuỳ mức) |
| TC-15.5 | AC-15 | T-105 | I | N | Header `Cache-Control` của `GET /` đã nhận diện | `no-store`/`no-cache` (tránh proxy/trình duyệt giữ trang người cũ). Nếu thiếu: ghi BUG minor |

### 2.2 Trang admin: đăng nhập (AC-16 → AC-19, AC-37 → AC-39, AC-45)

| TC | AC | Task | Loại | H/E/N | Bước | Kết quả mong đợi |
|---|---|---|---|---|---|---|
| TC-16.1 | AC-16 | T-106 | I | N | `GET` lần lượt `/admin`, `/admin/tools`, `/admin/admins`, `/admin/account/password` không cookie | 302 → `/admin/account/login` (có `returnUrl` an toàn) |
| TC-16.2 | AC-16 | T-106 | I | N | XHR/JSON: `GET /admin/tools/api`, `POST .../api`, `GET /admin/viindoo/departments`, `GET /admin/viindoo/employees/SVN0902`, `GET /admin/admins/api` | 401 (không 302 HTML, không lộ dữ liệu) |
| TC-16.3 | AC-16 | T-106 | I | N | Cookie **NV** (`HubEmployee`) gửi vào `/admin/*` | Vẫn bị chuyển đăng nhập (2 scheme tách biệt) |
| TC-16.4 | AC-16 | T-106 | I | N | Đăng nhập xong `returnUrl=https://evil.example` | Không redirect ra ngoài (open redirect) |
| TC-16.5 | AC-16 | T-106 | I | E | Trang login | Layout không có menu admin (smoke T-101) |
| TC-17.1 | AC-17 | T-106 | I | H | Super admin `SVN0001` + mật khẩu config đúng | Vào `/admin`, redirect `/admin/tools` |
| TC-17.2 | AC-17 | T-106 | I | H | Admin DB `SVN0010` + mật khẩu đúng (hash trong DB), mã còn active trên stub | Vào được |
| TC-17.3 | AC-17 | T-106 | I | E | Nhập mã chữ thường `svn0010` / có khoảng trắng | Hành vi xác định (chuẩn hoá hoặc báo sai); ghi lại. Không 500 |
| TC-17.4 | AC-17 | T-106 | I | E | Super admin với `Hub:SuperAdmins` đọc bằng `IOptionsMonitor`: đổi mật khẩu config lúc đang chạy | Mật khẩu mới có hiệu lực không cần restart; mật khẩu cũ không còn |
| TC-17.5 | AC-17 | T-106 | I | E | Config có mật khẩu rỗng | Không đăng nhập được (kể cả nhập rỗng) |
| TC-17.6 | AC-17 | T-106 | I | E | Mật khẩu có ký tự đặc biệt, Unicode, 200 ký tự | Đăng nhập đúng; không lỗi |
| TC-17.7 | AC-17 | T-106 | I | N | Thiếu antiforgery trên `POST login` | 400 |
| TC-18.1 | AC-18 | T-106 | I | N | Mã admin đúng, mật khẩu sai | "Sai mã hoặc mật khẩu"; không phiên |
| TC-18.2 | AC-18 | T-106 | I | N | Mã **không phải admin** (SVN0902 là NV thường), mật khẩu bất kỳ | **Cùng một thông báo** và cùng mã HTTP, cùng nội dung HTML (không phân biệt được 2 trường hợp) |
| TC-18.3 | AC-18 | T-106 | I | N | Mã không tồn tại / rỗng / mật khẩu rỗng | Cùng thông báo, không 500 |
| TC-18.4 | AC-18 | T-106 | I | E | Đo thời gian phản hồi: mã admin sai mật khẩu so với mã không phải admin | Chênh lệch không đáng kể (không lộ mã admin qua timing). Chỉ ghi nhận, mức minor nếu rõ ràng |
| TC-18.5 | AC-18, AC-46 | T-106 | I | N | Admin DB có mã không còn active, Viindoo đọc được, mật khẩu **đúng** | Không đăng nhập được, **cùng** thông báo "Sai mã hoặc mật khẩu" (xem TC-46.1) |
| TC-19.1 | AC-19 | T-106 | I | N | 5 lần sai liên tiếp cùng (IP, mã) rồi lần thứ 6 với **mật khẩu đúng** (D18) | Bị khoá, thông báo khoá tạm; không đăng nhập được kể cả mật khẩu đúng |
| TC-19.2 | AC-19 | T-106 | I | E | Sau 5 phút (clock giả) | Hết khoá, đăng nhập được. Tại 4m59s vẫn còn khoá |
| TC-19.3 | AC-19 | T-106 | I | E | 4 lần sai rồi 1 lần đúng | Đăng nhập được; bộ đếm được đặt lại (sau đó sai thêm 4 lần chưa khoá) |
| TC-19.4 | AC-19, PM-6 | T-106 | I | E | Khoá theo (IP, mã): cùng IP khác mã admin; cùng mã khác IP | Mã khác không bị khoá chung; IP khác (`RemoteIpAddress` khác) không bị khoá |
| TC-19.7 | AC-19, PM-6 | T-106 | I | N | 5 lần sai, rồi lần tiếp theo kèm header `X-Forwarded-For: 1.2.3.4` (đổi mỗi lần) | **Vẫn bị khoá**: hub không tin `X-Forwarded-For`, chỉ dùng IP kết nối trực tiếp. Nếu header né được khoá → BUG major |
| TC-19.8 | PM-6, D18 | T-104 | I | N | 20 lần `/enter` mã sai kèm `X-Forwarded-For` thay đổi | Vẫn khoá theo IP kết nối (cùng ý TC-19.7) |
| TC-19.5 | AC-19 | T-106 | I | N | 5 lần sai với mã **không tồn tại** | Cũng bị throttle (không phân biệt được mã admin tồn tại hay không) |
| TC-19.6 | AC-19 | T-106 | I | E | Khoá có ảnh hưởng `/enter` của NV không? | Không (2 throttle độc lập) |
| TC-37.1 | AC-37 | T-106 | I | H | Admin DB đăng nhập, `POST /admin/account/password` cũ đúng + mới ≥ 8 ký tự | Thành công; logout; đăng nhập bằng **mật khẩu mới** được, bằng **mật khẩu cũ** không |
| TC-37.2 | AC-37 | T-106 | I | N | Mật khẩu cũ sai | Báo lỗi, không đổi |
| TC-37.3 | AC-37 | T-106 | I | N | Mật khẩu mới < 8 ký tự / rỗng / trùng mật khẩu cũ (nếu có luật) | Báo lỗi, không đổi |
| TC-37.4 | AC-37 | T-106 | I | E | Đổi mật khẩu rồi dùng phiên **cũ** (cookie ở trình duyệt khác) | Phiên cũ bị vô hiệu ở yêu cầu kế tiếp (stamp `PasswordChangedAt`) |
| TC-37.5 | AC-37 | T-106 | I | E | Phiên đang đổi mật khẩu có bị đá ra không? | Hành vi xác định (đăng nhập lại hoặc được làm mới); ghi lại |
| TC-37.6 | AC-37 | T-106 | I | N | Super admin gọi `GET/POST /admin/account/password` | Bị từ chối (AC-38), không đổi mật khẩu config |
| TC-37.7 | AC-37 | T-106 | I | N | Thiếu antiforgery | 400 |
| TC-37.8 | AC-37 | T-106 | I | E | Kiểm DB: `PasswordHash` | Không phải plaintext; mỗi lần đổi hash khác (có salt); 2 admin cùng mật khẩu thì hash khác nhau |
| TC-38.1 | AC-38 | T-106 | I | H | Super admin đăng nhập bằng mã + mật khẩu trong config | Vào được; **không** cần bản ghi trong `Hub_Admin` |
| TC-38.2 | AC-38 | T-106 | I | N | Super admin: tìm mọi đường "đặt mật khẩu lần đầu", "quên mật khẩu", "đổi mật khẩu" trên giao diện (menu, route, link) | Không có. `/admin/account/password` từ chối super admin |
| TC-38.3 | AC-38 | T-106 | I | E | Config không khai mã super admin nào | App khởi động bình thường; chỉ admin DB đăng nhập được; không crash |
| TC-38.4 | AC-38 | T-106 | I | E | Nhiều super admin trong `Hub:SuperAdmins[i]` | Mỗi người đăng nhập bằng mật khẩu của riêng mình |
| TC-38.5 | AC-38 | T-106 | I | N | Quét response/log kiểm tra | Mật khẩu super admin không xuất hiện trong HTML, JSON, log |
| TC-39.1 | AC-39 | T-106 | I | H | Mã `SVN0001` vừa trong config vừa có bản ghi `Hub_Admin` (hash mật khẩu khác) | Đăng nhập bằng mật khẩu **config** được; bằng mật khẩu DB **không** được |
| TC-39.2 | AC-39 | T-109 | I | H | `GET /admin/admins/api` với trường hợp trên | Chỉ **một** dòng cho mã này, nhãn "Super admin (config)" |
| TC-39.3 | AC-39 | T-109 | I | N | Thêm admin DB với mã trùng super admin qua màn thêm | Bị từ chối (theo overview §7 "không trùng super admin") |
| TC-45.1 | AC-45 | T-106 | I | H | `POST /admin/account/logout` | Cookie `HubAdmin` bị xoá; `GET /admin/tools` bị chuyển sang login |
| TC-45.2 | AC-45, PM-4 | T-106 | I | N | Dùng lại cookie cũ (đã copy trước logout) sau logout | **PM-4 chấp nhận:** cookie cũ vẫn dùng được đến khi hết hạn (không có thu hồi phía server). **Không ghi bug**; ghi nhận trong report. Ngoại lệ: admin bị xoá (AC-34) hoặc đổi mật khẩu (TC-37.4) thì cookie cũ phải bị vô hiệu |
| TC-45.6 | AC-45, PM-4 | T-106 | I | E | Sau logout, cookie của **trình duyệt này** | Cookie `HubAdmin` bị xoá (header `Set-Cookie` hết hạn), vào `/admin` bị chuyển login |
| TC-45.3 | AC-45 | T-106 | I | N | `POST logout` thiếu antiforgery; `GET /admin/account/logout` | 400 / 405, không đăng xuất bằng GET (chống logout CSRF) |
| TC-45.4 | AC-45 | T-106 | E | H | Bấm "Đăng xuất" trên giao diện rồi Back | Back không hiện trang admin có dữ liệu (không tương tác được); vào lại phải login |
| TC-45.5 | AC-45 | T-106 | I | E | Admin đăng xuất nhưng phiên NV (`HubEmployee`) vẫn còn | Hai phiên độc lập, phiên NV không bị ảnh hưởng |

### 2.3 Trang admin: CRUD tool (AC-20 → AC-26)

| TC | AC | Task | Loại | H/E/N | Bước | Kết quả mong đợi |
|---|---|---|---|---|---|---|
| TC-20.1 | AC-20 | T-107 | I | H | `POST /admin/tools/api` đủ trường hợp lệ (tên, `https://...`, icon, màu, nhóm, thứ tự, bật, công khai) | `success:true`; bản ghi trong DB đúng; `UpdatedBy` = mã admin; thời gian giờ VN |
| TC-20.2 | AC-20 | T-107, T-105 | I | H | Tool vừa tạo (công khai) rồi `GET /` anonymous | Tool xuất hiện đúng nhóm/ô |
| TC-20.3 | AC-20 | T-107 | I | H | Tool tạo xong gán phòng ban Sản xuất; `GET /` bằng SVN0902 và SVN0903 | 0902 thấy, 0903 không |
| TC-20.4 | AC-20 | T-107 | I | E | Tạo không nhóm; nhóm có khoảng trắng đầu/cuối; thứ tự âm, 0, số lớn, ngoài int | Nhóm rỗng → null; trim; số ngoài kiểu → báo lỗi, không 500 |
| TC-20.5 | AC-20 | T-107 | I | E | Tạo 2 tool cùng tên | Cho phép (không unique, theo overview) |
| TC-20.6 | AC-20 | T-107 | I | E | Sửa tool: đổi tên/URL/icon/màu/nhóm | Cập nhật đúng; `UpdatedAt`, `UpdatedBy` đổi; quyền gán cũ giữ nguyên |
| TC-20.7 | AC-20 | T-107 | I | N | Sửa/xoá tool với id không tồn tại | `success:false`, 404, không 500 |
| TC-20.8 | AC-20 | T-107 | I | N | Mọi API tool khi chưa đăng nhập | 401 (đã có TC-16.2) |
| TC-20.9 | AC-20 | T-107 | E | H | Tạo tool qua giao diện Vuexy | Form lưu được; danh sách cập nhật; không cần tải lại thủ công |
| TC-21.1 | AC-21 | T-107 | E | H | Mở form, chọn icon | Chỉ chọn từ danh sách (≈100 icon Tabler); không có ô nhập tự do, không có input `type=file` |
| TC-21.2 | AC-21 | T-107 | E | H | Chọn màu | Chỉ ≈12 màu cố định; không có `input type=color`, không nhập mã hex |
| TC-21.3 | AC-21 | T-107 | I | N | API với icon `tabler-hacker-xyz`, `"><script>`, rỗng; màu `#ff0000`, `red` không có trong bảng | Bị từ chối, không lưu |
| TC-21.4 | AC-21 | T-107 | I | N | `multipart/form-data` có file ảnh gửi lên API tool | Không có endpoint upload; file bị bỏ qua/400; không lưu file nào lên đĩa |
| TC-21.5 | AC-21 | T-107 | U | E | `ToolPalette`: mọi icon/màu trong bảng có class CSS tương ứng (`hub-color-*`, `tabler-*` có trong Vuexy) | Không có key mồ côi (icon hiển thị trống) |
| TC-21.6 | AC-21 | T-107 | I | E | Icon mặc định khi bỏ trống | `tabler-apps` (theo overview) hoặc báo lỗi; ghi lại |
| TC-22.1 | AC-22 | T-107 | I | N | Tên rỗng / chỉ khoảng trắng | Báo lỗi, không lưu |
| TC-22.2 | AC-22 | T-107 | I | N | URL rỗng; `toast.local`; `/relative`; `ftp://x`; `javascript:alert(1)`; `data:text/html,..`; `file:///c:/x`; `//evil.com`; `http://` | Mọi trường hợp báo lỗi, không lưu |
| TC-22.3 | AC-22 | T-107 | I | H | URL hợp lệ: `http://toast.local/`, `https://x.vn/a?b=1#c`, `HTTP://X.vn`, IP `http://10.0.0.5:8080/` | Lưu được |
| TC-22.4 | AC-22 | T-107 | I | E | Biên độ dài: tên 100 / 101 ký tự; URL 500 / 501; nhóm 100 / 101 | 100/500/100 lưu được; 101/501/101 báo lỗi rõ ràng (không 500 do SQL truncation) |
| TC-22.5 | AC-22 | T-107 | E | N | Lưu form lỗi trên giao diện | Lỗi hiện ở từng ô, dữ liệu đã nhập không bị mất |
| TC-22.6 | AC-22 | T-107 | I | N | Tên chứa HTML/`<script>`, SQL `'; DROP`, Unicode, emoji | Lưu như text; hiển thị bị encode ở portal và admin; không lỗi |
| TC-23.1 | AC-23 | T-107 | I | H | Nhóm "Sản xuất" tự gõ | Lưu nguyên text; portal hiện khối đó |
| TC-23.2 | AC-23 | T-107 | I | H | Nhóm rỗng / chỉ khoảng trắng | Lưu null; portal vào khối "Khác" |
| TC-23.3 | AC-23, PM-5 | T-107, T-105 | I | E | Tool có nhóm "Khác", "khác", " KHÁC " cùng tool không nhóm | **Gộp chung một khối "Khác"** (không phân biệt hoa thường, đã trim) |
| TC-23.4 | AC-23, AC-6, PM-5 | T-107, T-105 | I | E | Nhóm `sản xuất`, `Sản xuất`, ` SẢN XUẤT ` | **Một khối duy nhất**; tên hiển thị lấy theo bản ghi có `SortOrder` nhỏ nhất trong nhóm |
| TC-23.6 | AC-23, PM-5 | T-107, T-105 | I | N | Nhóm `San xuat` (không dấu) cùng với `Sản xuất` | **Hai khối riêng** (phân biệt dấu) |
| TC-23.7 | AC-23, PM-5 | T-105 | U | E | Hàm gom nhóm: bằng `SortOrder`, tên có `İ`/`ß`/chữ hoa Unicode, chuỗi rỗng | Quy tắc so sánh ổn định (culture-invariant), không ném lỗi |
| TC-23.5 | AC-23 | T-107 | E | E | Form nhóm: có gợi ý nhóm đã có (nếu Dev làm) | Không bắt buộc; không có ô bắt buộc |
| TC-24.1 | AC-24 | T-107, T-105 | I | H | Tắt tool công khai A; `GET /` | A biến mất khỏi portal ở lần tải kế tiếp |
| TC-24.2 | AC-24 | T-107 | I | H | Sau tắt, kiểm DB | Bản ghi tool và `Hub_ToolAccess` còn nguyên |
| TC-24.3 | AC-24 | T-107 | I | H | Bật lại A | A hiện lại với đúng quyền cũ (công khai/phòng ban/cá nhân) |
| TC-24.4 | AC-24 | T-107, T-105 | I | E | Tool tắt và NV có quyền cá nhân | Không hiện với NV đó; admin vẫn thấy trong danh sách quản trị với trạng thái tắt |
| TC-24.5 | AC-24 | T-107 | I | E | Tắt tool khi NV đang mở portal (đã tải) | Lần tải kế tiếp mới biến mất (yêu cầu cho phép chưa cập nhật tức thì); không có cache cũ quá lâu (không cache server-side cho danh sách tool) |
| TC-25.1 | AC-25 | T-107 | E | H | Bấm xoá trên giao diện | Hiện SweetAlert2 xác nhận; **Hủy** thì không xoá |
| TC-25.2 | AC-25 | T-107 | E | H | Xác nhận xoá | Tool biến mất khỏi danh sách |
| TC-25.3 | AC-25 | T-107 | I | H | Xoá tool có quyền gán (phòng ban + cá nhân) | `Hub_ToolAccess` của tool bị xoá (cascade); quyền của tool khác không bị ảnh hưởng |
| TC-25.4 | AC-25 | T-107 | I | E | Xoá tool công khai; `GET /` | Biến mất khỏi portal |
| TC-25.5 | AC-25 | T-107 | I | N | `POST delete` không có antiforgery / không đăng nhập | 400 / 401, không xoá |
| TC-25.6 | AC-25 | T-107 | I | E | Xoá cùng một tool 2 lần liên tiếp (double click) | Lần 2 trả 404 êm; không 500 |
| TC-26.1 | AC-26 | T-107, T-105 | I | H | Có 3 tool cùng nhóm order 1, 2, 3; đổi thành 3, 2, 1 | Portal hiển thị theo thứ tự mới |
| TC-26.2 | AC-26 | T-107 | E | H | Đổi thứ tự trên giao diện (kéo thả hoặc sửa số theo thiết kế Dev) | Lưu được, danh sách admin hiện đúng thứ tự |
| TC-26.3 | AC-26 | T-107 | I | E | Thứ tự trùng, âm, 0 | Ổn định, quy tắc phụ theo `Name` |
| TC-26.4 | AC-26 | T-107, T-105 | I | E | Thứ tự là theo nhóm hay toàn cục? | Trong nhóm thứ tự theo `SortOrder` (AC-6); đổi thứ tự tool ở nhóm này không đổi thứ tự khối nhóm |

### 2.4 Trang admin: phân quyền (AC-27 → AC-32, AC-40 → AC-44)

| TC | AC | Task | Loại | H/E/N | Bước | Kết quả mong đợi |
|---|---|---|---|---|---|---|
| TC-27.1 | AC-27 | T-108, T-105 | I | H | Đặt tool X "Công khai"; `GET /` không cookie | Thấy X |
| TC-27.2 | AC-27 | T-108, T-105 | I | H | Như trên nhưng Viindoo lỗi | Vẫn thấy X |
| TC-27.3 | AC-27 | T-108 | I | E | Tool công khai **và** có gán phòng ban/cá nhân | Hiện 1 lần; bỏ công khai thì chỉ người được gán thấy |
| TC-27.4 | AC-27 | T-108 | I | E | Tool công khai nhưng tắt | Không hiện (AC-24) |
| TC-27.5 | AC-27 | T-108 | E | H | Công tắc "Công khai" trên giao diện | Lưu và áp dụng ở lần tải portal kế tiếp |
| TC-28.1 | AC-28 | T-108 | I | H | X gán phòng ban Sản xuất (id 10). Nhận diện SVN0902 | Thấy X |
| TC-28.2 | AC-28 | T-108 | I | N | Nhận diện SVN0903 (Kho) | Không thấy X |
| TC-28.3 | AC-28 | T-108 | I | N | Nhận diện SVN0905 (Lắp ráp, **con** của Sản xuất) | **Không** thấy X (D10 không kế thừa) |
| TC-28.4 | AC-28 | T-108 | I | N | Gán cho Lắp ráp (con); nhận diện SVN0902 (thuộc cha) | Không thấy (không kế thừa chiều ngược) |
| TC-28.5 | AC-28 | T-108 | I | E | Gán nhiều phòng ban cùng lúc (Sản xuất + Kho) | Cả hai nhóm NV thấy |
| TC-28.6 | AC-28 | T-108 | I | E | NV không có phòng ban (SVN0904) | Không thấy tool gán phòng ban; không lỗi null |
| TC-28.7 | AC-28 | T-108 | I | E | Phòng ban đã gán biến mất trên Viindoo (stub) | Mất tác dụng; màn admin đánh dấu (D11, xem TC-40.5) |
| TC-28.8 | AC-28 | T-108 | I | E | 2 phòng ban cùng tên khác id (Viindoo) | So khớp theo **id** chứ không theo tên |
| TC-28.9 | AC-28 | T-108 | E | H | Select2 chọn nhiều phòng ban: tìm, chọn, bỏ, lưu | Danh sách phòng ban lấy từ Viindoo (`complete_name`); lưu đúng; mở lại thấy đúng |
| TC-28.10 | AC-28 | T-108 | I | N | Viindoo lỗi khi mở màn phân quyền | Select2 báo "không tải được phòng ban" êm; không xoá mất quyền phòng ban đã lưu khi bấm Lưu |
| TC-29.1 | AC-29 | T-108 | I | H | X gán cá nhân `SVN0902`; SVN0902 vào hub | Thấy X |
| TC-29.2 | AC-29 | T-108 | I | N | SVN0903 vào hub | Không thấy X |
| TC-29.3 | AC-29 | T-108 | I | E | Gán mã nhập chữ thường `svn0902` / `0902` / có khoảng trắng | Chuẩn hoá thành `SVN0902` hoặc báo lỗi; không lưu giá trị sai dạng |
| TC-29.4 | AC-29 | T-108 | I | E | Gán nhiều mã (10 mã) trong một lần lưu; thêm mã trùng 2 lần | Lưu đủ; trùng không tạo 2 bản ghi, không vi phạm unique thành lỗi 500 |
| TC-29.5 | AC-29 | T-108 | I | E | Gỡ quyền cá nhân rồi lưu | SVN0902 không còn thấy X |
| TC-29.6 | AC-29 | T-108 | I | E | Lưu thay toàn bộ access trong 1 transaction: lỗi giữa chừng (mã thứ 3 sai) | Không lưu gì (rollback), quyền cũ còn nguyên |
| TC-30.1 | AC-30 | T-105 | I | H | Tool G (gán Sản xuất + gán SVN0902); SVN0902 vào hub | G xuất hiện **đúng 1 lần** (đếm trong HTML) |
| TC-30.2 | AC-30 | T-105 | I | E | G vừa công khai vừa gán phòng ban vừa gán cá nhân | 1 lần |
| TC-30.3 | AC-30 | T-105 | U | E | `ToolVisibility` với bản ghi access trùng/nhiều | Không nhân bản dòng (không `Join` gây trùng) |
| TC-30.4 | AC-30 | T-105 | E | E | Tìm kiếm tên G | Chỉ 1 kết quả |
| TC-31.1 | AC-31 | T-108, T-105 | I | H | Tool F không công khai, không access; `GET /` mọi loại người dùng (anonymous, SVN0902, SVN0903) | Không ai thấy F |
| TC-31.2 | AC-31 | T-108 | I | H | `GET /admin/tools` | F có cảnh báo đúng chữ "chưa gán cho ai"; tool có quyền thì không có cảnh báo |
| TC-31.3 | AC-31 | T-108 | I | E | Sau khi gán một người cho F | Cảnh báo biến mất |
| TC-31.4 | AC-31, Q8 (BA, chờ PM xác nhận) | T-108 | I | E | Tool F **đã tắt** và chưa gán | Có cảnh báo "chưa gán cho ai" (BA: cảnh báo áp dụng cả tool tắt) |
| TC-31.5 | AC-31 | T-108 | I | E | Tool chỉ có quyền cá nhân đều là mã không còn trên Viindoo (D11) | Không hiện cảnh báo "chưa gán" nhưng có cảnh báo "N quyền không còn trên Viindoo"; không ai thật thấy tool |
| TC-32.1 | AC-32 | T-108 | I | H | Thêm cá nhân `SVN0902` (active) | Lưu; `Label` = tên NV |
| TC-32.2 | AC-32 | T-108 | I | N | Thêm `SVN9999` không tồn tại | Báo lỗi, không lưu bản ghi nào của lần lưu đó |
| TC-32.3 | AC-32 | T-108 | I | N | Thêm `SVN0100` (không còn active) | Báo lỗi, không lưu |
| TC-32.4 | AC-32 | T-108 | I | N | Mã sai định dạng (`abc`, `SVN12`) | Báo lỗi định dạng, không gọi Viindoo |
| TC-32.5 | AC-32 | T-108 | I | N | Viindoo lỗi khi gán mã mới | Báo "không kiểm tra được", **không lưu** mã chưa xác thực (an toàn hơn là lưu) |
| TC-32.6 | AC-32, Q9 (BA, chờ PM xác nhận) | T-108 | I | E | Lưu lại tool đã có quyền cho `SVN0100` (đã nghỉ) mà admin không động tới mã đó | Không bị chặn vì mã cũ; chỉ mã **mới thêm** phải active (xem AC-42) |
| TC-40.1 | AC-40 | T-108 | I | H | `GET access` của tool có quyền cho SVN0902 (active) và SVN0100 (không còn) | Chỉ SVN0100 có `orphan:true`; SVN0902 `orphan:false` |
| TC-40.2 | AC-40 | T-108, T-109 | E | H | Màn quản trị trên giao diện | Nhãn đúng chữ "không còn trên Viindoo" cạnh mã SVN0100, nhìn rõ (màu cảnh báo) |
| TC-40.3 | AC-40 | T-109 | I | H | Admin DB `SVN0011` đã nghỉ trên Viindoo; mở danh sách admin | Có nhãn "không còn trên Viindoo" cho `SVN0011`; `SVN0010` thì không |
| TC-40.4 | AC-40 | T-108 | U | H | `AccessCheck.Mark` | Trả `true` / `false` / `null` đúng (null khi Viindoo lỗi) |
| TC-40.5 | AC-40 | T-108 | I | E | Quyền phòng ban trỏ đến phòng ban không còn trên Viindoo | Có đánh dấu tương tự |
| TC-40.6 | AC-40 | T-109 | I | E | Super admin trong danh sách khi mã đó không có trên Viindoo | **Không** bị đánh dấu (super admin không kiểm Viindoo, ADR-004) |
| TC-41.1 | AC-41 | T-104, T-108 | I | N | DB có quyền cá nhân `SVN0100`→X; `POST /enter` `0100` | "Nhân viên không tồn tại."; không phiên; không thấy X |
| TC-41.2 | AC-41 | T-108 | I | H | Sau TC-41.1 kiểm DB | Bản ghi `Hub_ToolAccess` của SVN0100 **vẫn còn** |
| TC-41.3 | AC-41 | T-104 | I | E | `SVN0100` có phiên cũ (cookie), rồi bị bỏ trên Viindoo; `GET /` **sau khi cache hết hạn** (`HubClock` +1h01m) | Cookie bị xoá, Anonymous, thông báo mã không còn hiệu lực |
| TC-41.5 | AC-41, PM-3 | T-104 | I | E | NV vừa bị lưu trữ trên Viindoo nhưng cache còn trong 1 giờ; `POST /enter` mã đó ở phút 30 | **PM-3 chấp nhận:** vẫn nhập được. Sau 1 giờ (cache hết hạn) báo "Nhân viên không tồn tại." Test kiểm cả hai mốc (59m còn, 61m mất), không coi mốc đầu là bug |
| TC-41.4 | AC-41 | T-108 | I | E | NV được kích hoạt lại trên Viindoo | Quyền cũ có tác dụng lại (bản ghi còn nguyên) |
| TC-42.1 | AC-42 | T-108 | I | H | Admin xoá quyền cá nhân của `SVN0100` (đánh dấu) rồi lưu | Bản ghi bị xoá khỏi DB |
| TC-42.2 | AC-42 | T-108 | I | N | Không có thao tác của admin: chạy request portal, request admin, đợi hết cache, restart app | Không có bản ghi nào bị **tự xoá**. Đếm `Hub_ToolAccess` trước/sau không đổi |
| TC-42.3 | AC-42 | T-109 | I | H | Admin DB `SVN0011` (không còn trên Viindoo) bị admin khác xoá | Xoá được (AC-34) |
| TC-42.4 | AC-42 | T-108 | I | E | Xoá quyền của mã đang bị đánh dấu khi Viindoo lỗi | Cho phép xoá (xoá không cần Viindoo) hoặc ghi lại; không 500 |
| TC-43.1 | AC-43 | T-108 | I | H | Stub lỗi; `GET /admin/tools` + `GET access` | Hiện cảnh báo đúng chữ "Không kiểm tra được trạng thái nhân viên" |
| TC-43.2 | AC-43 | T-108 | I | N | Cùng điều kiện, dữ liệu có SVN0100 (thực tế đã nghỉ) | **Không** nhãn "không còn trên Viindoo" cho bất kỳ mã nào (`orphan:null`) |
| TC-43.3 | AC-43 | T-109 | I | N | Cùng điều kiện ở danh sách admin | Cảnh báo + không đánh dấu admin nào |
| TC-43.4 | AC-43, Q11 (BA, chờ PM xác nhận) | T-108 | I | E | Viindoo trả danh sách **rỗng** (không có lỗi) | Coi như lỗi: hiện cảnh báo AC-43 và **không** đánh dấu hàng loạt "không còn trên Viindoo" |
| TC-43.5 | AC-43 | T-108 | I | E | Viindoo hồi phục sau lỗi | Nhãn hiển thị đúng ở lần tải kế |
| TC-44.1 | AC-44 | T-108 | I | H | `GET /admin/tools` (danh sách) và form/quyền của tool | Có đúng ghi chú "Phân quyền chỉ quyết định hiển thị link trong hub, không chặn truy cập trực tiếp vào trang của tool." |
| TC-44.2 | AC-44 | T-108 | E | H | Mở form phân quyền với Select2, mở modal | Ghi chú luôn nhìn thấy, không nằm sau thao tác ẩn/thu gọn mặc định |
| TC-44.3 | AC-44 | T-108 | I | E | Danh sách tool rỗng; tool công khai; tool chưa gán | Ghi chú vẫn hiện trong cả 3 trường hợp |
| TC-44.4 | AC-44 | T-108 | E | E | Mobile 360 px | Ghi chú không bị cắt |

### 2.5 Trang admin: quản lý admin (AC-33 → AC-36)

| TC | AC | Task | Loại | H/E/N | Bước | Kết quả mong đợi |
|---|---|---|---|---|---|---|
| TC-33.1 | AC-33 | T-109 | I | H | Admin DB (không phải super) thêm `SVN0903` kèm mật khẩu khởi tạo ≥ 8 ký tự | Thành công; DB có `Hub_Admin` với `PasswordHash` **khác** plaintext |
| TC-33.2 | AC-33 | T-109 | I | H | `SVN0903` đăng nhập admin bằng mật khẩu khởi tạo | Vào được |
| TC-33.3 | AC-33 | T-109 | I | H | Super admin thêm admin | Thành công (cả 2 loại admin đều thêm được, D12) |
| TC-33.4 | AC-33 | T-109 | I | N | Thêm mã không tồn tại/không active trên Viindoo | Báo lỗi, không lưu |
| TC-33.5 | AC-33 | T-109 | I | N | Thêm mã đã là admin (DB) / trùng super admin | Báo lỗi, không tạo bản ghi trùng |
| TC-33.6 | AC-33 | T-109 | I | N | Mật khẩu < 8 ký tự, rỗng | Báo lỗi |
| TC-33.7 | AC-33 | T-109 | I | N | Mã sai định dạng | Báo lỗi định dạng |
| TC-33.8 | AC-33 | T-109 | I | N | Viindoo lỗi khi thêm admin | Báo "không kiểm tra được", không lưu |
| TC-33.9 | AC-33 | T-109 | I | N | NV thường (không admin) gọi API thêm admin | 401 |
| TC-33.10 | AC-33 | T-109 | I | E | Đặt lại mật khẩu admin khác (nút đặt lại); admin đó có phiên cũ | Mật khẩu mới dùng được; phiên cũ bị vô hiệu (stamp) |
| TC-33.11 | AC-33 | T-109 | I | E | Kiểm không lộ hash/mật khẩu trong JSON danh sách admin | JSON không chứa `PasswordHash` |
| TC-34.1 | AC-34 | T-109 | I | H | Admin A xoá admin DB B | B không đăng nhập admin được nữa |
| TC-34.2 | AC-34 | T-106, T-109 | I | H | B có phiên đang mở (cookie) trước khi bị xoá; sau khi xoá B gọi `GET /admin/tools` | **Yêu cầu kế tiếp** bị 302/401 (OnValidatePrincipal kiểm tồn tại) |
| TC-34.3 | AC-34 | T-109 | I | N | Xoá admin không tồn tại / đã xoá | 404 êm |
| TC-34.4 | AC-34 | T-109 | I | E | Xoá B rồi thêm lại B với mật khẩu mới | Cookie cũ của B **không** hồi sinh (stamp khác); đăng nhập bằng mật khẩu mới được |
| TC-34.5 | AC-34 | T-109 | I | E | Xoá admin cuối cùng trong DB khi super admin còn | Cho phép; super admin vẫn đăng nhập |
| TC-34.6 | AC-34 | T-109 | E | H | Giao diện xoá admin | Có xác nhận (SweetAlert2); Hủy thì không xoá |
| TC-34.7 | AC-34 | T-109 | I | N | Thiếu antiforgery | 400 |
| TC-35.1 | AC-35 | T-109 | I | N | Admin DB gọi API xoá chính mình | Bị từ chối (server), bản ghi còn |
| TC-35.2 | AC-35 | T-109 | E | N | Giao diện: dòng của chính mình | Nút xoá ẩn/disable, hoặc bấm ra lỗi rõ ràng |
| TC-35.3 | AC-35 | T-109 | I | N | Cố xoá mình bằng đổi hoa thường mã, thêm khoảng trắng, id khác | Vẫn bị từ chối (so theo mã chuẩn hoá) |
| TC-35.4 | AC-35 | T-109 | I | E | Super admin xoá "chính mình" | Bị từ chối (AC-36) |
| TC-36.1 | AC-36 | T-109 | I | N | Admin DB gọi API xoá super admin (mã trong config) | Bị từ chối |
| TC-36.2 | AC-36 | T-109 | I | N | Super admin gọi API xoá super admin khác | Bị từ chối |
| TC-36.3 | AC-36 | T-109 | I | H | Danh sách admin | Super admin hiển thị với nhãn "Super admin (config)", không có nút xoá/đặt lại mật khẩu |
| TC-36.4 | AC-36, Q12 (BA, chờ PM xác nhận) | T-109 | I | E | Mã super admin có thêm bản ghi DB (AC-39) rồi cố xoá bản ghi DB đó | Bị từ chối: bản ghi DB trùng super admin không xoá riêng qua giao diện (danh sách chỉ 1 dòng) |

### 2.6 Admin và Viindoo: AC-46 → AC-48 (mới ở REQ v1.2, thay cho giả định G5)

| TC | AC | Task | Loại | H/E/N | Bước | Kết quả mong đợi |
|---|---|---|---|---|---|---|
| TC-46.1 | AC-46 | T-106 | I | N | Admin DB `SVN0011`; stub bỏ `SVN0011` (không tồn tại) hoặc không active; Viindoo **đọc được**; đăng nhập đúng mã, đúng mật khẩu | Bị từ chối, thông báo **đúng "Sai mã hoặc mật khẩu"** (cùng nội dung/mã HTTP với TC-18.1) |
| TC-46.2 | AC-46 | T-106, T-109 | I | H | Sau TC-46.1 kiểm DB | Bản ghi `Hub_Admin` của `SVN0011` **còn nguyên** |
| TC-46.3 | AC-46, AC-40, AC-42 | T-109 | I | H | Danh sách admin có `SVN0011` bị đánh dấu; admin khác xoá `SVN0011` | Có nhãn "không còn trên Viindoo"; xoá được |
| TC-46.4 | AC-46 | T-106 | I | E | NV được kích hoạt lại trên Viindoo (stub có mã) sau khi từng bị từ chối, **trong cùng 1 giờ** (cache) rồi sau 1 giờ | Sau khi cache làm mới thì đăng nhập lại được. Trong 1 giờ cache thì hành vi theo PM-3 (ghi lại) |
| TC-46.5 | AC-46 | T-106 | I | N | Admin DB còn active nhưng mật khẩu **sai** | "Sai mã hoặc mật khẩu" (không lộ lý do) |
| TC-46.6 | AC-46 | T-106 | I | N | Admin DB đã nghỉ, đăng nhập sai 5 lần | Bị throttle như AC-19 (không bỏ qua throttle) |
| TC-47.1 | AC-47 | T-106 | I | H | Stub chế độ **lỗi**; admin DB `SVN0010` đăng nhập đúng | Đăng nhập thành công (bỏ qua kiểm "còn active") |
| TC-47.2 | AC-47 | T-106 | I | H | Stub lỗi; admin DB mà thực tế đã nghỉ (không biết được) đăng nhập đúng | Đăng nhập được (chấp nhận theo AC: tránh khoá admin khi Viindoo gián đoạn) |
| TC-47.3 | AC-47 | T-106 | I | N | Stub lỗi; admin DB sai mật khẩu | Vẫn "Sai mã hoặc mật khẩu"; Viindoo lỗi không mở cửa cho mật khẩu sai |
| TC-47.4 | AC-47 | T-106 | I | E | Viindoo lỗi dạng: timeout, HTTP 500, JSON hỏng, danh sách rỗng bất thường | Đều coi là "không đọc được" (cùng nhánh AC-47), không 500 |
| TC-47.5 | AC-47 | T-106 | I | E | Sau khi đăng nhập lúc Viindoo lỗi, Viindoo hồi phục và admin vẫn đang dùng phiên | Phiên không bị đá ra giữa chừng chỉ vì lần kiểm "còn active" sau đó. (Nếu bị đá và admin đã nghỉ thật: chấp nhận; nếu admin còn active mà bị đá: BUG) |
| TC-48.1 | AC-48 | T-106 | I | H | Super admin `SVN0001`; Viindoo bình thường; mã **có** trên stub | Đăng nhập được |
| TC-48.2 | AC-48 | T-106 | I | H | Super admin; Viindoo **lỗi** | Đăng nhập được |
| TC-48.3 | AC-48 | T-106 | I | H | Super admin; Viindoo đọc được và mã `SVN0001` **không tồn tại/không active** trên stub | Vẫn đăng nhập được (không bị kiểm Viindoo) |
| TC-48.4 | AC-48 | T-106 | I | N | Super admin sai mật khẩu | "Sai mã hoặc mật khẩu"; vẫn bị throttle (AC-19) |
| TC-48.5 | AC-48, AC-39 | T-106 | I | E | Mã super admin trùng bản ghi admin DB đã nghỉ trên Viindoo | Đăng nhập bằng mật khẩu config được (config ưu tiên, bỏ qua kiểm Viindoo) |
| TC-48.6 | AC-48 | T-106 | I | E | Super admin đã đăng nhập, mã bị gỡ khỏi `appsettings.json` (đọc bằng `IOptionsMonitor`) | Phiên bị vô hiệu ở yêu cầu kế tiếp, hoặc ghi lại hành vi thực tế (AC chưa nêu) |

## 3. Kiểm tra giao diện dùng chung (không gắn AC, thuộc NFR "Responsive", "i18n")

Xem thêm mục 5. Smoke T-101 được Dev viết; QA chạy lại.

## 4. Ma trận truy vết AC → TC

| AC | TC | Loại chính | Task |
|---|---|---|---|
| AC-1 | 01.1–01.4 | I, E | T-105 |
| AC-2 | 02.1–02.5 | I, U | T-104, T-105 |
| AC-3 | 03.1–03.3 | I, E | T-104, T-105 |
| AC-4 | 04.1–04.3 | E, I | T-104, T-105 |
| AC-5 | 05.1–05.4 | I | T-104 |
| AC-6 | 06.1–06.5 | I, E | T-105 |
| AC-7 | 07.1–07.2 | I | T-105 |
| AC-8 | 08.1–08.6 | E, U | T-105 |
| AC-9 | 09.1–09.3 | E | T-105 |
| AC-10 | 10.1–10.4 | I, E, M | T-105 |
| AC-11 | 11.1–11.6 | I, E | T-104, T-105 |
| AC-12 | 12.1–12.6 | U, I | T-103, T-104 |
| AC-13 | 13.1–13.12 | E, I, M | T-104, T-105 |
| AC-14 | 14.1–14.10 | I, E | T-104, T-105 |
| AC-15 | 15.1–15.5 | I, E | T-104, T-105 |
| AC-16 | 16.1–16.5 | I | T-106 |
| AC-17 | 17.1–17.7 | I | T-106 |
| AC-18 | 18.1–18.5 | I | T-106 |
| AC-19 | 19.1–19.8 | I | T-106 |
| AC-20 | 20.1–20.9 | I, E | T-107 |
| AC-21 | 21.1–21.6 | E, I, U | T-107 |
| AC-22 | 22.1–22.6 | I, E | T-107 |
| AC-23 | 23.1–23.7 | I, E, U | T-107, T-105 |
| AC-24 | 24.1–24.5 | I | T-107, T-105 |
| AC-25 | 25.1–25.6 | E, I | T-107 |
| AC-26 | 26.1–26.4 | I, E | T-107, T-105 |
| AC-27 | 27.1–27.5 | I, E | T-108, T-105 |
| AC-28 | 28.1–28.10 | I, E | T-108 |
| AC-29 | 29.1–29.6 | I | T-108 |
| AC-30 | 30.1–30.4 | I, U, E | T-105 |
| AC-31 | 31.1–31.5 | I | T-108, T-105 |
| AC-32 | 32.1–32.6 | I | T-108 |
| AC-33 | 33.1–33.11 | I | T-109 |
| AC-34 | 34.1–34.7 | I, E | T-106, T-109 |
| AC-35 | 35.1–35.4 | I, E | T-109 |
| AC-36 | 36.1–36.4 | I | T-109 |
| AC-37 | 37.1–37.8 | I | T-106 |
| AC-38 | 38.1–38.5 | I | T-106 |
| AC-39 | 39.1–39.3 | I | T-106, T-109 |
| AC-40 | 40.1–40.6 | I, U, E | T-108, T-109 |
| AC-41 | 41.1–41.5 | I | T-104, T-108 |
| AC-42 | 42.1–42.4 | I | T-108, T-109 |
| AC-43 | 43.1–43.5 | I | T-108, T-109 |
| AC-44 | 44.1–44.4 | I, E | T-108 |
| AC-45 | 45.1–45.6 | I, E | T-106 |
| AC-46 | 46.1–46.6 (+ 18.5) | I | T-106, T-109 |
| AC-47 | 47.1–47.5 | I | T-106 |
| AC-48 | 48.1–48.6 (+ 39.1, 39.2) | I | T-106 |

Quyết định PM → TC: PM-1 → 13.5 · PM-2 → 13.10–13.12 · PM-3 → 41.5, 46.4 · PM-4 → 45.2, 45.6 · PM-5 → 23.3, 23.4, 23.6, 23.7 · PM-6 → 19.4, 19.7, 19.8, M-09.
Các dòng AC-12/13/14/18/19/23/31/32/36/41/43/45 ở trên có thêm TC mới ở v1.1 (12.6, 13.11–13.12, 14.8–14.10, 19.7–19.8, 23.6–23.7, 41.5, 45.6).

Đủ **48/48 AC**, mỗi AC có ít nhất 1 happy, 1 negative hoặc edge. AC không có "N" thuần (AC-1, AC-6, AC-26, AC-27 …) có negative được thể hiện qua edge (ví dụ tắt/lỗi Viindoo); nếu thấy thiếu khi chạy sẽ bổ sung ở report thực thi.

## 5. Test bổ sung ngoài AC (quyết định D, NFR, giả định)

| TC | Nguồn | Task | Loại | H/E/N | Bước | Kết quả mong đợi |
|---|---|---|---|---|---|---|
| TC-X.1 | D18 throttle `/enter` | T-104 | I | N | 20 lần `POST /enter` mã không tồn tại cùng IP trong 5 phút, rồi lần 21 | Bị khoá 2 phút (thông báo riêng); hết 2 phút thì dùng lại được |
| TC-X.2 | D18 | T-104 | I | E | 25 lần nhập **mã đúng** liên tục cùng IP | Không bị khoá (mã đúng không bị tính) |
| TC-X.3 | D18 | T-104 | I | E | 19 mã sai + 1 mã đúng + 19 mã sai | Không khoá (mốc đếm chỉ theo mã sai trong cửa sổ 5 phút, ghi lại cách tính) |
| TC-X.4 | ~~G5~~ | — | — | — | **Đã bỏ ở v1.1:** G5 thành AC-46/47/48, test ở mục 2.6 | — |
| TC-X.5 | D4/D17 | T-101 | I | H | Quét repo: `.gitignore` có `appsettings.json`, `publish/`, `*.zip`; `appsettings.example.json` tồn tại và **không** chứa secret (mật khẩu, chuỗi kết nối thật) | Đạt |
| TC-X.6 | D17 | T-101 | I | H | Chạy `dotnet publish`, kiểm `appsettings.json` trong thư mục publish | **D17: file này được publish.** Tài liệu đã được Tech Lead sửa ở T-003 (Q13 đóng). **Đã chạy ở T-101: PASS** |
| TC-X.7 | Ràng buộc "chỉ đọc Viindoo" | T-103 | U | N | `ViindooRpc` gọi method ngoài `search_read`/`read`/`fields_get` (`write`, `create`, `unlink`, `execute_kw` tuỳ ý) | Throw, không gửi request |
| TC-X.8 | Ràng buộc "limit" | T-103 | U | N | `search_read` không có limit | Throw. Stub fail test nếu có request thiếu `limit` > 0 |
| TC-X.9 | D2 | T-103 | I | N | Viindoo lỗi lúc khởi động app, request đầu tiên | App không sập; portal công khai hoạt động |
| TC-X.10 | D5/ADR-005 | T-104 | I | E | `grep` source: cookie NV (`HubEmployee`) chỉ được đọc/ghi trong `EmployeeAuth` | Đúng (kiểm bằng review/grep, không phải hành vi) |
| TC-X.11 | D9 | T-105 | I | N | Bấm/mở tool; kiểm DB và log | Không có bảng/bản ghi/log theo dõi lượt mở tool |
| TC-X.12 | D11 (REQ NF #9) | T-102 | I | N | Kiểm schema DB và dữ liệu sau mọi luồng | Không có bảng nhân viên/phòng ban; chỉ lưu mã và `Label` |
| TC-X.13 | D13 | T-102 | I | H | Tên bảng | Đúng `Hub_Tool`, `Hub_ToolAccess`, `Hub_Admin` |
| TC-X.14 | T-102 | T-102 | M | H | Đọc `db/scripts/001_Init.sql`: có `USE [svn_pentaho]`, tên 3 phần, idempotent. **QA không chạy script trên DB thật** (không kết nối DB). Chạy 2 lần trên SQL Server do user cung cấp thì nhờ user (M-10) | Đọc đạt; chạy lần 2 không lỗi |
| TC-X.15 | NFR bảo mật | T-101 | I | N | Mọi `POST` thiếu antiforgery | 400 (duyệt toàn bộ route POST) |
| TC-X.16 | NFR bảo mật | T-105 | I | N | XSS: tên tool, nhóm, URL, `Label` chứa `<img onerror>` | Bị encode ở portal và admin; JS không dùng `innerHTML` với dữ liệu người dùng |
| TC-X.17 | NFR bảo mật | T-106 | I | N | Cookie `HubAdmin`, `HubEmployee`: cờ `HttpOnly`, `SameSite`, `Secure` (khi HTTPS) | Có `HttpOnly`; `SameSite` ít nhất Lax; ghi lại `Secure` |
| TC-X.18 | NFR bảo mật | T-104 | I | N | Quét log/exception | Không log mật khẩu hay token |
| TC-X.19 | NFR hiệu năng | T-105 | I | E | Seed 100 tool, 500 access, cache Viindoo ấm; `POST /enter` + `GET /` | Phản hồi server nhanh (mục tiêu ≤ 2 giây tổng, đo trên máy thật ở M-03) |
| TC-X.20 | NFR chịu lỗi | T-104 | I | N | Request song song 50 lần khi cache hết hạn (stampede) | Chỉ 1 lần gọi Viindoo, không 500 (ghi lại) |
| TC-X.21 | NFR i18n | T-105 | I | H | Mọi thông báo/nhãn giao diện | Tiếng Việt đúng chính tả, đúng các chuỗi trong AC (kiểm chuỗi nguyên văn) |
| TC-X.22 | NFR responsive | T-105 | M | H | Xem M-05 | |
| TC-X.23 | Sub-path | T-101 | I | E | Chạy app dưới `PathBase=/hub` | Link/asset/AJAX đều đúng (`data-base`, không còn `~/` thô) |
| TC-X.24 | Smoke | T-101 | I | H | `/` và `/admin/account/login` render đúng layout; CSS Vuexy tải được (200) | Đạt |

## 6. Danh sách test case manual trên máy thật

Chạy sau khi Dev hoàn tất T-105..T-109 và deploy lên môi trường test (IIS), do QA thực hiện cùng user/PM nếu cần quyền.

| ID | Mục đích | AC/TC liên quan | Chuẩn bị | Bước | Kết quả mong đợi | Cần user cho phép? |
|---|---|---|---|---|---|---|
| M-01 | **Timer 10 phút thật** trên trình duyệt thật | AC-13, TC-13.1–13.4 | Máy xưởng hoặc laptop, Chrome + 1 trình duyệt thứ 2 (Edge/Firefox) | 1) Nhập mã. 2) Không động vào máy, bấm giờ bằng đồng hồ ngoài. 3) Quan sát lúc 9:30, 10:00, 10:30. Lặp lại với: (a) tab hub hiện; (b) chuyển sang tab khác; (c) khoá màn hình/sleep; (d) mỗi loại thao tác chạm/gõ/cuộn/di chuột ở phút 9 | Tự thoát đúng ~10:00 (trừ khi có thao tác); thông báo "Đã tự thoát do không thao tác"; tab nền/sleep thoát ngay khi quay lại | Không |
| M-02 | **Phiên 12 giờ / đóng mở trình duyệt** | AC-14, AC-15 | Một máy dùng chung thật | 1) Nhập mã. 2) Đóng hẳn trình duyệt, mở lại sau 3 phút → còn nhận diện. 3) Đóng, mở lại sau 11 phút → không nhận diện. 4) Nhập mã buổi sáng, thao tác liên tục (ví dụ cứ 5 phút gõ tìm kiếm) và kiểm lúc ~12 giờ sau | Còn ≤ 10 phút: nhận diện; > 10 phút: không. Sau 12 giờ dù thao tác vẫn phải nhập lại. (Ca 12 giờ thật chạy qua ngày; nếu không khả thi thì chỉ dựa vào TC-14.x bằng đồng hồ giả và ghi rõ trong report) | Không |
| M-03 | **Viindoo thật (chỉ đọc)**: mã thật, thẻ lạ, trùng, nhiều phòng ban, thời gian phản hồi | AC-2, 3, 12, 28, 40, 41; TC-X.19; cache | Tài khoản Viindoo **chỉ đọc** đã được user cho phép (D19 chỉ cho phép Tech Lead đọc thử; **QA cần được PM/user cho phép riêng**) | 1) Nhập vài mã thật do user chỉ định (nhân viên thật; ghi mã dưới dạng ẩn danh trong report). 2) Nhập mã người đã nghỉ. 3) Mã trùng (VD `SVN0892` nếu còn). 4) Đo thời gian từ bấm đến hiện lưới. 5) Kiểm phòng ban null. Không ghi gì lên Viindoo | Đúng tên/phòng ban, ≤ 2 giây khi cache nóng; không lỗi | **Có.** Chưa có quyền, nên chưa chạy. Không lưu dữ liệu cá nhân vào repo/report |
| M-04 | **Viindoo lỗi thật** (D2) | AC-5, AC-27, AC-43, TC-27.2 | Môi trường test | Chặn kết nối tới Viindoo (đổi URL/ngắt mạng ở máy test, không đụng Viindoo thật) rồi: vào `/`; nhập mã; vào màn admin | Tool công khai vẫn xem; thông báo "Không kiểm tra được mã, thử lại sau"; admin thấy "Không kiểm tra được trạng thái nhân viên", không đánh dấu nhầm | Không |
| M-05 | **Responsive** | AC-1, 6, 11, 44; TC-X.22 | Điện thoại Android/iOS, tablet, màn hình xưởng | Mở portal và admin, nhập mã, tìm kiếm, bấm tool, xoay màn hình | Không cuộn ngang; nút "Đổi người" thấy được; chạm bấm được (≥ 44 px); bàn phím số hiện cho ô mã (`inputmode=numeric`) | Không |
| M-06 | **Máy dùng chung kịch bản thật** | AC-11, 13, 15; D1 | 1 máy xưởng, 2 người thật hoặc 2 vai | Người A nhập, dùng, bỏ đi. Người B tới: có thấy tool của A không (trước 10 phút, và sau)? "Đổi người" có dễ thấy? Back/F5 sau tự thoát | Hợp lý theo D1. Ghi nhận phản hồi người dùng thật | Cần 1–2 người dùng |
| M-07 | **Mở tool ở tab mới & quản lý nhiều tab** | AC-10, G7, TC-13.5, TC-13.10 | Chrome, Edge, Safari (nếu có iPad) | Bấm tool, popup blocker, Ctrl+click, quay lại hub sau khi làm việc ở tool 11 phút, mở 2 tab hub | Tab mới mở, không bị chặn popup; ghi lại hành vi theo G7 | Không |
| M-08 | **Gõ tiếng Việt thật** | AC-8 | Bàn phím Telex/VNI trên Windows và điện thoại | Gõ "báo cáo", "bao cao", "Đơn hàng", "don hang" ở ô tìm kiếm | Lọc đúng, không giật, không mất chữ khi IME đang gõ dở | Không |
| M-09 | **Cả xưởng chung 1 IP (throttle)** | TC-X.1, AC-19 | Môi trường test sau reverse proxy/NAT | 1) Nhiều máy cùng IP cùng nhập mã. 2) 1 người nhập sai mã liên tục. | Người khác cùng IP vẫn nhập mã đúng được. Admin sai 5 lần theo (IP, mã) không khoá admin khác mã | Không |
| M-10 | **Deploy IIS & script SQL thật** | T-101, T-102, T-110, D17, TC-X.5/X.6/X.14 | Server test do user cung cấp, **không phải DB thật** của QA | Làm đúng README: tạo `appsettings.json` từ example, chạy `001_Init.sql` (do **user** chạy), publish IIS. Chạy script lần 2. Kiểm `appsettings.json` có theo publish không (D17). Khởi động lại app pool: phiên NV/admin có tồn tại (Data Protection key cố định)? | README đủ và đúng; script chạy lại không lỗi; super admin đăng nhập được; mật khẩu không lộ ở log | **Có** (user chạy SQL, QA không kết nối DB) |
| M-11 | **Quét secret** | D4, ràng buộc an toàn | Repo sau khi Dev xong | `grep` mật khẩu, connection string, tên server thật trong repo, docs, report, `appsettings.example.json`; kiểm `git ls-files` không có `appsettings.json`, `publish/`, `.db` | Không có secret hay dữ liệu cá nhân thật | Không |
| M-12 | **Trình duyệt** | Toàn bộ portal/admin | Chrome, Edge, Firefox, Safari | Chạy nhanh các luồng chính: nhập mã, tìm kiếm, tạo tool, gán quyền, xoá có xác nhận | Hoạt động nhất quán | Không |

## 7. Chiến lược thực thi

- Mỗi task T-10x xong, Dev báo; QA checkout `feat/T-10x-*`, chạy `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`, rồi các TC của task đó (cột Task ở mục 2). TC có 2 task chỉ chạy đủ khi cả hai task đã merge/ở cùng nhánh tích hợp.
- Thứ tự theo phụ thuộc: T-101 → T-102 ∥ T-103 → T-104 → T-105 ∥ T-106 → T-107 → T-108 ∥ T-109 → T-110. Một số TC (13.x e2e, 15.x, 20.2, 24.x, 26.x, 27.x) chỉ chạy được sau T-105 và T-107/108.
- Test tự động QA viết nằm trong `tests/` (integration trong `tests/SigmaHub.Tests/Integration/`, e2e trong `tests/SigmaHub.E2E/` nếu được duyệt). Không sửa code ứng dụng.
- Đồng hồ: dùng `HubClock` giả cho mọi TC thời gian (10 phút, 12 giờ, 5 phút khoá). Không dùng `Thread.Sleep` lâu.
- Bug ghi vào `docs/qa/BUG-xxx.md`. Kết luận mỗi task theo CLAUDE.md: `DONE` khi mọi TC của task pass (kể cả manual đến hạn), `BUG_FOUND` khi có bug.
- Test **không** đọc `appsettings.json` thật, **không** gọi Viindoo thật, **không** kết nối DB thật (trừ M-03 và M-10 khi được phép).

## 8. Câu hỏi mở / đã đóng (cập nhật v1.1)

| # | Trạng thái | Kết luận | TC |
|---|---|---|---|
| Q1 | Đóng | Playwright **chưa duyệt**; TC loại E chạy thủ công (mục 1.3) | mọi TC E |
| Q2 | **Mở** | BA mặc định "mỗi mã đều hợp lệ" (chưa có trong D15). BA khuyên hỏi user; PM xác nhận | TC-12.6 |
| Q3 | Đóng | PM-1 | TC-13.5 |
| Q4 | Đóng | PM-2 (dùng chung cookie, thao tác ở tab nào cũng đặt lại bộ đếm) | TC-13.10–13.12 |
| Q5 | Đóng | PM-6 (không tin `X-Forwarded-For`) | TC-19.4, 19.7, 19.8 |
| Q6 | Đóng | PM-4 | TC-45.2, 45.6 |
| Q7 | Đóng | PM-5 | TC-23.3, 23.4, 23.6, 23.7 |
| Q8 | **Chờ PM xác nhận** (BA suy từ AC: cảnh báo cả tool tắt) | | TC-31.4 |
| Q9 | **Chờ PM xác nhận** (chỉ kiểm mã mới thêm) | | TC-32.6 |
| Q10 | Đóng | PM-3 | TC-41.3, 41.5 |
| Q11 | **Chờ PM xác nhận** (danh sách rỗng = lỗi) | | TC-43.4 |
| Q12 | **Chờ PM xác nhận** (bản ghi DB trùng super admin không xoá riêng) | | TC-36.4 |
| Q13 | Đóng | Tech Lead đã sửa docs (T-003); T-101 PASS theo D17 | TC-X.6 |
| Q14 | Đóng | AC-14 đã viết lại (v1.2) | TC-14.1–14.10 |
| Q15 | Đóng | G5 → AC-46/47/48 | mục 2.6 |

Điểm mới QA thấy khi cập nhật v1.1 (chưa là câu hỏi chặn):
- PM-2 và AC-13: "thao tác ở tab nào cũng đặt lại bộ đếm chung". `portal.js` đếm idle theo từng tab (`Date.now()` trong JS), còn cookie dùng chung. Thiết kế hiện tại (ADR-002) có thể làm tab idle `POST /leave` xoá phiên của tab đang dùng. Test TC-13.10 sẽ kiểm; nếu lỗi thì ghi BUG ở T-105.
- AC-47/AC-48 ngụ ý admin DB đã nghỉ vẫn đăng nhập được khi Viindoo lỗi; chấp nhận theo AC.

## 9. Lịch sử thay đổi
- **v1.1 (T-006)**: khớp REQ v1.2. Viết lại ngữ cảnh AC-14 và thêm TC-14.8–14.10 (bảng chân trị 2 điều kiện); thêm mục 2.6 (AC-46..48, 17 TC); thêm TC theo PM-1..PM-6 (13.5, 13.10–13.12, 19.7–19.8, 23.3–23.7, 41.5, 45.2, 45.6); cập nhật TC theo Q2, Q8, Q9, Q11, Q12 (BA, chờ PM xác nhận); bỏ TC-X.4 (G5); đổi TC loại E sang chạy thủ công (Playwright chưa duyệt); cập nhật ma trận (48 AC) và bảng câu hỏi. Số TC theo AC tăng từ 242 lên 271.
- **v1.0 (T-004)**: bản đầu, 45 AC.
