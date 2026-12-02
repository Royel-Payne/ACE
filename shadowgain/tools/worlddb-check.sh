#!/usr/bin/env bash
# worlddb-check.sh - prove every shadowgain/worlddb migration is present in a running ace_world.
#
#   ./worlddb-check.sh            # LIVE
#   ./worlddb-check.sh --test     # sg-test
#
# WHY (233, 2026-12-01). Config.js has Offline.AutoUpdateWorldDatabase on. At startup ACE imports any newer
# ACE-World-16PY-Patches release OVER ace_world. The 226 restart (2026-10-22) did exactly that with v0.9.296 and
# silently wiped 001-007 on LIVE and TEST: The Fence, The Muleskinner, both Armor Set Extraction Tools and more,
# unnoticed for six weeks. The fix is that the migrations now live in the content folder (/ace/Content/shadowgain/),
# which ACE re-applies on every startup, after the update check. This script is the alarm in case that ever stops working.
#
# Every worlddb/*.sql carries one line:
#   -- MARKER: <one SELECT returning 1 when the migration's effect is present, 0 when not>
# A file with no MARKER line fails the check too: a migration nobody can verify is how this went unseen.
#
# Exit 0 = all present. Exit 1 = something missing (names it). Exit 2 = a query failed (sql.sh's error is shown).
set -uo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
DIR="$HERE/../worlddb"
TARGET_ARGS=()
[ "${1:-}" = "--test" ] && TARGET_ARGS=(--test)

fail=0; err=0
for f in "$DIR"/*.sql; do
  name=$(basename "$f")
  marker=$(grep -m1 '^-- MARKER: ' "$f" | sed 's/^-- MARKER: //')
  if [ -z "$marker" ]; then echo "NO-MARKER  $name"; fail=1; continue; fi
  out=$(bash "$HERE/sql.sh" "${TARGET_ARGS[@]}" "$marker")
  rc=$?
  if [ $rc -ne 0 ]; then echo "ERROR      $name (sql.sh exit $rc)"; err=1; continue; fi
  if [ "$out" = "1" ]; then echo "ok         $name"; else echo "MISSING    $name"; fail=1; fi
done

[ $err -ne 0 ] && { echo "worlddb-check: a marker query FAILED - result unknown"; exit 2; }
[ $fail -ne 0 ] && { echo "worlddb-check: MIGRATIONS MISSING - see above"; exit 1; }
echo "worlddb-check: all migrations present"
