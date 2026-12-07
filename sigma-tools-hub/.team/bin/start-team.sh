#!/usr/bin/env bash
# Start the sigma-tools-hub agent team in a herdr tab named "team".
# Roster (D24): dev (claude opus) | techlead (claude sonnet) / qa (opencode, free model). BA removed (PM covers it).
# Safe to re-run: if all agents are alive it only lists them.
set -euo pipefail

if [ "${HERDR_ENV:-}" != "1" ]; then
  echo "Must run inside a herdr pane." >&2; exit 1
fi

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
ROLES="$ROOT/.team/roles"
QA_DIR="$ROOT/../sigma-tools-hub-qa"   # QA works in its own git worktree

alive() { herdr agent get "$1" >/dev/null 2>&1; }

start_claude() { # name model pane
  echo "Starting $1 (claude $2) in $3 ..."
  herdr agent start "$1" --kind claude --pane "$3" --timeout 90000 -- \
    --model "$2" --permission-mode auto --name "$1" \
    --append-system-prompt-file "$ROLES/$1.md" >/dev/null
}

need=()
for a in dev techlead qa; do alive "$a" || need+=("$a"); done
if [ ${#need[@]} -eq 0 ]; then echo "All agents already running."; herdr agent list; exit 0; fi
if [ ${#need[@]} -ne 3 ]; then
  echo "Partial team alive; missing: ${need[*]}. Close the 'team' tab and re-run, or start manually." >&2; exit 1
fi

tab_json="$(herdr tab create --workspace "$HERDR_WORKSPACE_ID" --cwd "$ROOT" --label team)"
p_left="$(jq -r '.result.root_pane.pane_id' <<<"$tab_json")"
p_tr="$(herdr pane split "$p_left" --direction right --cwd "$ROOT" --no-focus | jq -r '.result.pane.pane_id')"
p_br="$(herdr pane split "$p_tr" --direction down --cwd "$ROOT" --no-focus | jq -r '.result.pane.pane_id')"

sleep 1  # let shells reach their prompt
start_claude dev opus "$p_left"
start_claude techlead sonnet "$p_tr"

# QA: opencode with a free model; OPENCODE_CONFIG picks model + instructions.
qa_cwd="$ROOT"; [ -d "$QA_DIR" ] && qa_cwd="$QA_DIR"
herdr pane run "$p_br" "export OPENCODE_CONFIG=$ROOT/.team/opencode-qa.json; cd $qa_cwd" >/dev/null
sleep 1
echo "Starting qa (opencode) in $p_br ..."
herdr agent start qa --kind opencode --pane "$p_br" --timeout 90000 >/dev/null

herdr agent list | jq -r '.result.agents[] | "\(.pane_id)\t\(.agent)\t\(.agent_status)\t\(.terminal_title_stripped)"'
echo "Team is up. Note: a fresh Claude pane may show a 'Teach auto mode' dialog — dismiss with Esc."
