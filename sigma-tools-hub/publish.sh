#!/usr/bin/env bash
# Build, test and publish SigmaHub for IIS, then zip the output (README "Deploy lên IIS").
# Usage: ./publish.sh            build + unit tests + e2e tests + publish + zip
#        ./publish.sh --skip-e2e skip the Playwright e2e suite
# The zip is written only when every step passes. publish/ and *.zip are gitignored.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
cd "$ROOT"
OUT="$ROOT/publish"
SKIP_E2E=0
[ "${1:-}" = "--skip-e2e" ] && SKIP_E2E=1

step() { printf '\n\033[1;34m==> %s\033[0m\n' "$1"; }
fail() { printf '\n\033[1;31mFAILED: %s\033[0m\n' "$1" >&2; exit 1; }

step "Git"
SHA="$(git rev-parse --short HEAD)"
BRANCH="$(git branch --show-current)"
echo "branch $BRANCH @ $SHA"
if [ -n "$(git status --porcelain)" ]; then
  echo "warning: uncommitted changes are included in this build:"; git status --short
fi

step "Build (Release)"
dotnet build -c Release -v q || fail "build"

step "Unit / integration tests"
dotnet test tests/SigmaHub.Tests -c Release --no-build -v q || fail "unit tests"

if [ "$SKIP_E2E" = 0 ]; then
  step "E2E tests (Playwright)"
  dotnet test tests/SigmaHub.E2E -c Release -v q || fail "e2e tests"
fi

step "Publish"
rm -rf "$OUT"
dotnet publish src/SigmaHub.Web -c Release -o "$OUT" -v q || fail "publish"

step "Server config"
# The dev appsettings.json is published as-is (D17); clear the dev-only SQLite key so the server uses SQL Server,
# then check the settings the README checklist asks for. Values are never printed.
python3 - "$OUT/appsettings.json" <<'EOF' || fail "appsettings.json checklist"
import json, re, sys
p = sys.argv[1]
s = open(p, encoding='utf-8').read()
s = re.sub(r'("HubSqlite"\s*:\s*)"[^"]*"', r'\1""', s)
open(p, 'w', encoding='utf-8').write(s)
c = json.loads(re.sub(r'^\s*//.*$', '', s, flags=re.M))
cs, hub, vi = c.get('ConnectionStrings', {}), c.get('Hub', {}), c.get('Viindoo', {})
problems = []
if not cs.get('Hub'): problems.append('ConnectionStrings:Hub is empty')
if hub.get('DevSeed'): problems.append('Hub:DevSeed must be false')
admins = hub.get('SuperAdmins') or []
if not admins or any(not a.get('Password') for a in admins): problems.append('Hub:SuperAdmins missing or has an empty password')
missing = [k for k in ('Url', 'Db', 'Login', 'Password') if not vi.get(k)]
if missing: problems.append('Viindoo keys empty: ' + ', '.join(missing))
sg = c.get('Signage', {})
store = sg.get('StoragePath') or ''
# Relative paths land inside the site folder, where a new release could wipe the uploaded files.
if int(sg.get('MaxFileMb') or 500) > 2048: problems.append('Signage:MaxFileMb is above the 2048 MB IIS upload limit in web.config')
if store and not re.match(r'^([A-Za-z]:[\\/]|\\\\|/)', store): problems.append('Signage:StoragePath must be empty or an absolute path outside the site')
for m in problems: print('  - ' + m)
if problems: sys.exit(1)
print('ok: SQL Server connection set, HubSqlite cleared, DevSeed off, %d super admin(s), Viindoo configured, signage networks: %d' % (len(admins), len(sg.get('AllowedNetworks') or [])))
EOF
if find "$OUT" -name '*.db*' | grep -q .; then fail "a SQLite file ended up in publish/"; fi
if [ -d "$OUT/media" ]; then fail "dev signage uploads (media/) ended up in publish/"; fi
grep -q 'maxAllowedContentLength' "$OUT/web.config" || fail "web.config lost the upload limit"
grep -q 'aspNetCore' "$OUT/web.config" || fail "web.config has no aspNetCore handler"

step "Zip"
ZIP="$ROOT/sigma-tools-hub-$(date +%Y%m%d-%H%M)-$SHA.zip"
(cd "$OUT" && zip -qr "$ZIP" .) || fail "zip"
printf '\n\033[1;32mDone.\033[0m\n  folder: %s\n  zip:    %s (%s)\n' "$OUT" "$ZIP" "$(du -h "$ZIP" | cut -f1)"
echo "Next: run db/scripts not yet applied on the server, stop the IIS site/app pool, unzip over the site folder, start it."
