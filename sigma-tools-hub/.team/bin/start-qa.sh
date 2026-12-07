#!/usr/bin/env bash
# Lean mode (D30): start only the qa agent (opencode, free model) in a new herdr tab.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
QA_DIR="$ROOT/../sigma-tools-hub-qa"
if herdr agent list | grep -q '"name":"qa"'; then echo "qa already running"; exit 0; fi
[ -d "$QA_DIR" ] || git -C "$ROOT" worktree add --detach "$QA_DIR" main
pane=$(herdr tab create --label qa | grep -o '"pane_id":"[^"]*"' | head -1 | cut -d'"' -f4)
herdr pane run "$pane" "export OPENCODE_CONFIG=$ROOT/.team/opencode-qa.json; cd $QA_DIR" >/dev/null
herdr agent start qa --kind opencode --pane "$pane" --timeout 90000 >/dev/null
echo "qa started in $pane"
