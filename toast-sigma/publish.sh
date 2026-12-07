#!/usr/bin/env bash
# Build, test và publish Toast cho IIS rồi nén zip (lấy từ sigma-tools-hub/publish.sh, chỉnh cho Toast 01/12/2026).
# Cách dùng: ./publish.sh               build + test + publish + kiểm tra appsettings + zip
#            ./publish.sh --skip-tests  bỏ bước test
# Zip chỉ được tạo khi mọi bước đều qua. publish/ và toast-*.zip đã gitignore.
# Zip chứa thẳng các file (không bọc thư mục publish/): trên server tạo thư mục C:\inetpub\wwwroot\SigmaToast\<ddMMyy-HHmm>\, chép zip vào, Extract here.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
cd "$ROOT"
OUT="$ROOT/publish"
SKIP_TESTS=0
[ "${1:-}" = "--skip-tests" ] && SKIP_TESTS=1

step() { printf '\n\033[1;34m==> %s\033[0m\n' "$1"; }
fail() { printf '\n\033[1;31mFAILED: %s\033[0m\n' "$1" >&2; exit 1; }

step "Git"
SHA="$(git rev-parse --short HEAD)"
BRANCH="$(git branch --show-current)"
echo "branch $BRANCH @ $SHA"
# Chỉ cảnh báo file đã theo dõi bị sửa (file zip cũ chưa theo dõi thì bỏ qua)
if [ -n "$(git status --porcelain --untracked-files=no)" ]; then
  echo "warning: bản build có cả thay đổi chưa commit (dòng ver cuối màn /toast vẫn ghi commit $SHA):"; git status --short --untracked-files=no
fi

step "Build (Release)"
dotnet build -c Release -v q || fail "build"

if [ "$SKIP_TESTS" = 0 ]; then
  step "Test"
  dotnet test tests/Toast.Tests -c Release --no-build -v q || fail "test"
fi

step "Publish"
rm -rf "$OUT"
# Server IIS Windows x64 (giống các bản trước: có Toast.Web.exe, thư viện native SkiaSharp / SQLite chỉ bản Windows, chạy trên .NET 8 Hosting Bundle của server)
dotnet publish src/Toast.Web -c Release -r win-x64 --self-contained false -o "$OUT" -v q || fail "publish"
[ -f "$OUT/Toast.Web.exe" ] && [ -f "$OUT/libSkiaSharp.dll" ] || fail "thiếu Toast.Web.exe / libSkiaSharp.dll (bản win-x64)"

step "Kiểm tra appsettings.json"
# appsettings.json của máy dev được publish nguyên (server dùng file này, màn Cài đặt sửa thẳng file này).
# Xoá ToastSqlite (chỉ cho máy dev) để server dùng SQL Server, rồi kiểm tra các mục bắt buộc. Không in giá trị bí mật.
python3 - "$OUT/appsettings.json" <<'EOF' || fail "appsettings.json"
import json, re, sys
p = sys.argv[1]
s = open(p, encoding='utf-8-sig').read()
s2 = re.sub(r'("ToastSqlite"\s*:\s*)"[^"]*"', r'\1""', s)
if s2 != s:
    open(p, 'w', encoding='utf-8').write(s2)
    print('đã xoá ConnectionStrings:ToastSqlite trong bản publish')
c = json.loads(re.sub(r'^\s*//.*$', '', s2, flags=re.M))
cs, toast, vi = c.get('ConnectionStrings', {}), c.get('Toast', {}), c.get('Viindoo', {})
problems = []
if not cs.get('Toast'): problems.append('ConnectionStrings:Toast trống (có thể đặt ở appsettings.Production.json trên server thì bỏ qua cảnh báo này)')
admins = toast.get('AdminUsers') or []
if not admins or any(not a.get('Password') for a in admins): problems.append('Toast:AdminUsers trống hoặc có mật khẩu trống')
missing = [k for k in ('Url', 'Db', 'Login', 'Password') if not vi.get(k)]
if missing: problems.append('Viindoo thiếu: ' + ', '.join(missing))
ops = [o.get('Value') for o in (c.get('LabelTemplateOptions', {}).get('Operations') or [])]
for m in problems: print('  - ' + m)
if problems: sys.exit(1)
print('ok: SQL Server đã đặt, %d tài khoản admin, Viindoo đủ, PushProduction=%s, WriteDashboardLog=%s, Công đoạn: %s'
      % (len(admins), toast.get('PushProduction', 'Off'), toast.get('WriteDashboardLog', False), ', '.join(o for o in ops if o)))
EOF
# Không mang file của máy dev lên server: DB SQLite, khoá Data Protection, log trạm
if find "$OUT" \( -name '*.db' -o -name '*.db-*' -o -name '*.db.bak-*' \) | grep -q .; then fail "có file SQLite trong publish/"; fi
rm -rf "$OUT/keys" "$OUT/logs"

step "Zip"
ZIP="$ROOT/toast-$(date +%d%m%y-%H%M)-$SHA.zip"
(cd "$OUT" && zip -qr "$ZIP" . -x '*.DS_Store') || fail "zip"
# File phải nằm ở gốc zip (Extract here ra thẳng Toast.Web.dll, web.config...)
[ "$(unzip -Z1 "$ZIP" | grep -cx 'web.config')" = 1 ] || fail "web.config không nằm ở gốc zip"
printf '\n\033[1;32mXong.\033[0m\n  thư mục: %s\n  zip:     %s (%s)\n' "$OUT" "$ZIP" "$(du -h "$ZIP" | cut -f1)"
echo "Tiếp: chạy db/scripts chưa chạy trên server, tạo thư mục C:\\inetpub\\wwwroot\\SigmaToast\\<ddMMyy-HHmm>\\, chép zip vào, Extract here, trỏ site IIS sang thư mục đó."
