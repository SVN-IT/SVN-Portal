# T-105 — dev — DONE

## Đã làm
Branch `feat/T-105-portal-grid`, tách từ `feat/T-104-employee-auth`. Có 5 commit, chưa push:
- `cfc13b9 test: stop loading local appsettings files in HubFactory`
- `46f0185 feat: add ToolVisibility query, grouping and tile color palette`
- `69bbbc7 feat: add SQLite-only dev seed behind Hub:DevSeed flag`
- `049efb8 feat: render portal tool grid with search and idle sign-out timer`
- `d864606 test: cover tool visibility, grouping, dev seed and portal grid`

Lưu ý: riêng commit `cfc13b9` không build được độc lập, vì test của nó dùng `DevSeed.ConfigKey` (có từ `69bbbc7`). Từ đầu branch tới HEAD thì build đủ. Nếu Tech Lead cần từng commit đều build được, tôi sẽ sắp xếp lại.

### Quyền và nhóm: `Features/Portal/ToolVisibility.cs` (ADR-003)
- `Query(db, employee)` chạy một query EF:
  - Anonymous: `IsActive && IsPublic`.
  - NV đã nhận diện: `IsActive && (IsPublic || Any(employee = code) || Any(department = deptId))`.
  - Mỗi tool chỉ xuất hiện một lần (AC-30). Phòng ban so đúng id, không kế thừa (D10).
  - NV không có phòng ban thì bỏ điều kiện phòng ban.
- `Group(tiles)` là hàm thuần:
  - Nhóm theo tên đã trim, không phân biệt hoa thường, nhưng **phân biệt dấu** (PM-5).
  - Tên hiển thị lấy từ tool có `SortOrder` nhỏ nhất trong nhóm.
  - Nhóm rỗng, null hoặc "Khác" (mọi kiểu hoa thường) gộp vào khối "Khác", và khối này luôn đứng cuối (D8).
  - Thứ tự nhóm: theo tên, so sánh culture `vi-VN`. Thứ tự tool trong nhóm: `SortOrder`, rồi tên, rồi Id.
- `IsSafeUrl`: chỉ render URL tuyệt đối `http`/`https`. Đây là lớp phòng thủ thêm; validate chính vẫn ở API admin (T-107).

### Bảng màu: `Features/Tools/ToolPalette.cs`
- 12 khoá màu kiểu Odoo (D7), mỗi khoá có class `.hub-color-<key>` trong `site.css`. Có test kiểm 2 bên khớp nhau.
- `SafeColor` và `SafeIcon` trả về mặc định khi dữ liệu lạ: icon chỉ nhận dạng `tabler-[a-z0-9-]`.
- **Danh sách icon chọn sẵn chưa làm**, để T-107 làm. T-107 sẽ dùng chung file này.

### Giao diện: `Index.cshtml` + `site.css`
- Lưới kiểu app menu Odoo/Viindoo: ô vuông 64px bo góc 1rem có nền màu, icon Tabler trắng, tên bên dưới (tối đa 2 dòng). Trên điện thoại ô còn 56px. Dùng class Vuexy.
- Mỗi nhóm có một tiêu đề (AC-6).
- Phần đầu trang:
  - Chưa nhận diện: form `SVN` + 4 số.
  - Đã nhận diện: lời chào; trên màn nhỏ lời chào hiện dưới thanh trên.
  - Luôn có ô tìm kiếm `#pt-search`.
- Tile mở link bằng `target="_blank" rel="noopener noreferrer"` (D6, AC-10).
- Thông báo trạng thái: "Chưa có tool nào." khi lưới rỗng, "Không tìm thấy tool" (`#pt-empty`) khi tìm không ra (AC-9).

### JS
- `wwwroot/js/shared/api.js`: `HubApi.post` gắn `X-Requested-With`, `RequestVerificationToken` và base lấy từ `data-base`. Gặp 401 thì mặc định chuyển sang trang login admin; trang nào cần xử lý khác thì truyền `onUnauthorized`.
- `wwwroot/js/portal/portal.js`, viết dạng IIFE:
  - **Tìm kiếm** (AC-8, AC-9): bỏ dấu (NFD, bỏ dấu kết hợp, đ thành d), không phân biệt hoa thường, lọc xuyên nhóm. Nhóm không còn tool nào thì ẩn.
  - **Kiểm định dạng ở trình duyệt** (AC-4): không đúng 4 chữ số thì không submit, viền đỏ, báo "Mã phải gồm đúng 4 chữ số."
  - **Timer tự thoát** (AC-13, ADR-002 bản mới):
    - Lắng nghe `pointerdown`, `keydown`, `touchstart`, `mousemove`, `scroll`, ghi nhận tối đa 1 lần/giây.
    - Mốc thao tác cuối lưu ở `localStorage['hub.lastActivity']`.
    - Thời gian rảnh = `Date.now() − max(mốc của tab, mốc trong localStorage)`, kiểm mỗi 15 giây và khi có `visibilitychange`/`focus`.
    - Rảnh đủ 10 phút (lấy từ `data-idle-seconds`) thì `POST /leave?idle=true`, rồi reload với thông báo "Đã tự thoát do không thao tác".
    - Tab quay lại sau khi đã quá hạn thì sự kiện đầu tiên sẽ gọi thoát, không gọi touch, nên không làm phiên sống lại.
  - **Nhiều tab** (PM-2):
    - Nhập mã, Đổi người hay tự thoát đều ghi `localStorage['hub.sessionChanged']`. Tab khác nghe sự kiện `storage` thì reload sau 1,5 giây.
    - Độ trễ này để tab gây ra thay đổi lấy được thông báo TempData trước.
    - Nếu không dùng được `localStorage` thì mỗi tab tự đếm riêng.
  - **`/touch`**, theo chốt của Tech Lead (PM chuyển): throttle cả đầu lẫn cuối, chu kỳ 1 phút.
    - Có thao tác và lần touch trước đã cách ≥ 1 phút thì gửi ngay.
    - Nếu chưa đủ 1 phút thì hẹn đúng 1 lần gửi bù vào mốc `lastTouch + 1 phút`, và chỉ gửi nếu từ lần touch trước có thao tác mới.
    - `/touch` trả 401 thì reload.
    - Nhờ vậy lần touch cuối luôn đến sau thao tác cuối, nên server hết hạn trong khoảng [thao tác cuối + 10, + 11] phút. Sai lệch AC-14b ở T-104 đã được xử lý theo cách này.

### Seed dữ liệu mẫu cho dev: `Data/DevSeed.cs`
- Chỉ chạy khi **có** `ConnectionStrings:HubSqlite` **và** `Hub:DevSeed = true`. Bảng Tools đã có dữ liệu thì không chạy.
- Nếu gọi trên SQL Server thì throw (có test).
- Dữ liệu mẫu: 11 tool, URL `https://example.com/...`. Có sẵn các trường hợp cần xem:
  - Nhóm `sản xuất ` (viết thường, có khoảng trắng) gộp với `Sản xuất`.
  - Nhóm `khác` và nhóm rỗng gộp vào khối Khác.
  - 1 tool tắt; 1 tool không công khai, gán cho phòng ban `1` và mã `SVN0001`.
- Key `Hub:DevSeed` đã thêm vào `appsettings.example.json` với giá trị `false`. File `appsettings.json` dev ở máy tôi đặt `true`; file này gitignore, không commit.
  Theo D17 file này được publish, nhưng seed chỉ chạy với SQLite nên không ảnh hưởng server.

### HubFactory bỏ `appsettings*.json` của máy (T-101 finding 1, điều kiện approve của T-106)
- Test đã bắt được lỗi thật: `appsettings.json` dev có `DevSeed: true`, khiến DB test bị seed và test lưới sai kết quả.
- Đã sửa: `HubFactory` gỡ mọi `JsonConfigurationSource` có tên `appsettings*`, và set thêm `Hub:DevSeed=false`.
- Có test `Machine_appsettings_files_are_not_loaded`: không còn provider nào là `appsettings`, `Hub:DevSeed` là false, `Hub:SuperAdmins:0` là null.

## File thay đổi
- `src/SigmaHub.Web/Features/Portal/`: `ToolVisibility.cs` (mới), `PortalController.cs`, `PortalViewModel.cs`, `Index.cshtml`
- `src/SigmaHub.Web/Features/Tools/ToolPalette.cs` (mới, chỉ có phần màu)
- `src/SigmaHub.Web/Data/DevSeed.cs` (mới), `Program.cs`, `appsettings.example.json` (`Hub:DevSeed`)
- `src/SigmaHub.Web/wwwroot/css/site.css`, `wwwroot/js/shared/api.js` (mới), `wwwroot/js/portal/portal.js` (mới)
- `tests/SigmaHub.Tests/`: `ToolVisibilityTests.cs`, `DevSeedTests.cs`, `PortalGridTests.cs` (mới); `HubFactory.cs`, `SmokeTests.cs`

Không thêm dependency, không dùng npm hay bundler.

## Kết quả kiểm tra (lệnh đã chạy + kết quả thật)
- `dotnet build --no-incremental -warnaserror`: `0 Warning(s) 0 Error(s)`
- `dotnet test`, chạy 2 lần: `Passed! - Failed: 0, Passed: 173, Skipped: 0, Total: 173`. T-105 có 39 test mới.
- `dotnet format --verify-no-changes`:
  - Lần đầu **fail**: lỗi WHITESPACE ở `PortalGridTests.cs`.
  - Đã chạy `dotnet format` để sửa. Chạy lại thì exit 0.
- `node --check` cho `portal.js` và `api.js`: OK.
- Kiểm JS bằng harness node chạy `portal.js` thật với DOM, đồng hồ, timer và `localStorage` giả. File harness nằm trong scratchpad, **không commit**. Kết quả 11/11 ok:
  - Touch gửi ngay khi lần trước đã quá 1 phút. Trong vòng 1 phút không gửi thêm.
  - Đúng 1 lần gửi bù tại `lastTouch + 1 phút`, và lần touch cuối nằm sau thao tác cuối.
  - Không có thao tác mới thì không gửi bù.
  - Chưa tới 10 phút thì không thoát. Quá 10 phút thì `leave?idle=true` được gọi trong vòng 15 giây và có ghi `hub.sessionChanged`.
  - Thao tác ở tab khác (qua `localStorage`) giữ phiên của tab này. Khi mọi tab đều rảnh thì thoát.
  - Thao tác sau khi đã quá hạn thì gọi thoát, không gọi touch.
  - Hàm bỏ dấu: 7/7 trường hợp đúng, gồm `toa` khớp `Toast`, `ke hoach` khớp `Kế hoạch`, `dang ky` và `ĐĂNG` khớp `Đăng ký`.
- Chạy app thật với seed (`dotnet run`, SQLite dev):
  - Thứ tự nhóm: Báo cáo, Nhân sự, Sản xuất, Khác. Có 9 tile.
  - `sản xuất ` đã gộp vào Sản xuất, `khác` gộp vào Khác. Tool tắt và tool không công khai bị ẩn.
- Test C# theo AC:
  - **AC-1:** anonymous chỉ thấy tool công khai đang bật, có form mã.
  - **AC-2:** NV thấy tool công khai, tool của phòng ban mình và tool gán riêng, kèm tên.
  - **AC-7:** tool của người khác hoặc phòng ban khác bị ẩn.
  - **AC-30:** tool được gán theo nhiều đường vẫn ra 1 lần, kiểm cả ở query lẫn kết quả đã nhóm.
  - **D10:** phòng ban `50` không khớp với `5`.
  - **AC-6, PM-5:** thứ tự nhóm, "Khác" cuối, gộp hoa thường và khoảng trắng nhưng phân biệt dấu, tên hiển thị theo `SortOrder` nhỏ nhất, 6 biến thể của "Khác", thứ tự tile.
  - **AC-10:** tile có `target="_blank"` và `rel="noopener noreferrer"`.
  - **D2:** có cookie nhưng Viindoo lỗi thì chỉ hiện tool công khai, kèm cảnh báo.
  - Dữ liệu xấu không bị render: URL `javascript:`, tool tắt; màu hoặc icon lạ thì về mặc định.
  - Trang có ô tìm kiếm, `#pt-empty`, `data-idle-seconds=600`, và các script được serve.

## Hướng dẫn QA
```fish
cd ~/work/sigma-tools-hub; git checkout feat/T-105-portal-grid
# appsettings.json dev: đặt "Hub": { "DevSeed": true }. Nếu hub-dev.db đã có tool thì seed không chạy
cd src/SigmaHub.Web; dotnet run --launch-profile http   # http://localhost:5138/
```
- Giao diện:
  - Lưới icon chia nhóm, "Khác" ở cuối. Thử ở độ rộng điện thoại.
  - Gõ `ke hoach`, `toa`, `DANG` vào ô tìm kiếm thì lọc ngay. Gõ `xyz` thì hiện "Không tìm thấy tool".
  - Bấm tile thì mở tab mới.
- Ô mã: nhập `12a` rồi Xác nhận thì báo lỗi ngay trên trình duyệt, không có request gửi đi (kiểm ở tab Network).
- Timer 10 phút, nhiều tab, `/touch` mỗi phút: dev không có Viindoo nên không nhận diện được NV, phần này cần Viindoo thật (phải có user cho phép qua PM) hoặc e2e có stub.
  Logic đã được kiểm bằng harness node ở trên. Nếu QA muốn dùng harness thì tôi sẽ đưa vào `tests/`, vì `tests/` thuộc QA nên chờ QA hoặc PM đồng ý.
- Mẹo: muốn kiểm nhanh timer thì sửa tạm hằng `IdleTimeout` trong `EmployeeAuth` (giá trị `data-idle-seconds` lấy từ đó). Không commit thay đổi này.

## Câu hỏi / rủi ro / việc còn lại
- **`ToolPalette` (vùng của T-107):** tôi đã tạo phần màu trước, vì lưới cần class màu. T-107 thêm danh sách icon vào cùng file và dùng lại `SafeIcon`/`SafeColor`.
- **Mã màu:** 12 mã hex do tôi chọn sao cho icon trắng đủ tương phản. Nếu user hoặc Tech Lead muốn đúng palette của Odoo thì chỉ cần sửa `site.css`.
- **Thông báo "Đã tự thoát" khi có nhiều tab:** thông báo dùng TempData, nên chỉ một tab hiện được (tab tự thoát đầu tiên, các tab khác reload chậm 1,5 giây). Các tab còn lại chỉ thấy trang ở trạng thái chưa nhận diện.
- **Khả năng truy cập:** chỉ mới kiểm sơ bằng `focus-visible` trên tile. Chưa kiểm bằng screen reader.
