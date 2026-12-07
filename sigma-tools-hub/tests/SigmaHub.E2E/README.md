# E2E Playwright — hướng dẫn chạy

Project này **không nằm trong `SigmaHub.sln`**: `dotnet test` toàn solution vì thế không bao giờ cần browser.
Chạy riêng bằng lệnh:

```sh
dotnet test tests/SigmaHub.E2E
```

Mọi test browser có `[Trait("Category", "E2E")]`. Nếu sau này project được đưa vào solution, lọc bằng
`dotnet test --filter "Category!=E2E"` để chạy suite thường trên máy chưa cài browser.

## Cài Chromium cho Playwright (lần đầu)

Lệnh dưới đây chỉ tải browser về máy, **không** gọi Viindoo thật, **không** đụng SQL Server:

```sh
dotnet build tests/SigmaHub.E2E
pwsh tests/SigmaHub.E2E/bin/Debug/net8.0/playwright.ps1 install chromium
```

- macOS: nếu chưa có `pwsh`, cài bằng `brew install --cask powershell`.
- Có thể dùng `dotnet tool install --global playwright && playwright install chromium` (phải cùng phiên bản 1.65.1).
- Browser được lưu trong `~/Library/Caches/ms-playwright` (macOS), `%LOCALAPPDATA%\ms-playwright` (Windows) hoặc
  `~/.cache/ms-playwright` (Linux). Đặt `PLAYWRIGHT_BROWSERS_PATH` nếu muốn đổi thư mục.

Khi **không có** Chromium, test browser được **skip** (không fail), kèm thông báo cài đặt ở trên.
Trong CI muốn bắt buộc phải có browser thì đặt biến môi trường `E2E_REQUIRE_BROWSER=1`.

## Harness JS (T-111)

`tests/js/*.js` chạy bằng `node` trên `src/SigmaHub.Web/wwwroot/js/portal/portal.js`, không cần browser;
nếu máy không có `node` thì các test này được skip. Chạy tay để xem chi tiết từng dòng:

```sh
node tests/SigmaHub.E2E/bin/Debug/net8.0/js/portal-qa.check.js src/SigmaHub.Web/wwwroot/js/portal/portal.js
node tests/SigmaHub.E2E/bin/Debug/net8.0/js/portal-timer.check.js src/SigmaHub.Web/wwwroot/js/portal/portal.js
```

## Nguyên tắc cách ly

App chạy trên Kestrel `127.0.0.1` với SQLite tạm + Data Protection key tạm, mọi cấu hình (kể cả super admin)
đều đưa qua `UseSetting`/in-memory. `appsettings*.json` của máy dev bị loại bỏ khỏi configuration,
Viindoo là `ViindooStub`, tool trỏ tới `*.tool.test` được chặn và trả về nội dung giả.
Không đọc file cấu hình thật, không gọi mạng ngoài, không ghi secret vào repo.
