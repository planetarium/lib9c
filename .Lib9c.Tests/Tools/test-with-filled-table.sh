#!/usr/bin/env bash
# Runs the whole .Lib9c.Tests suite with filled rotation tables, the way a mainnet or an
# internal network build has them (this branch keeps both tables empty).
#
#   .Lib9c.Tests/Tools/test-with-filled-table.sh [extra dotnet test args...]
#
# It checks out HEAD into a temporary worktree, fills ConsensusKeyRotation.DefaultEntries and
# PatchOperatorRotation.DefaultEntries with sample entries made from fixed test keys (no real
# key), runs the suite there, prints the summary and the failed tests, and removes the worktree.
#
# The script fails (non-zero) if the tables cannot be filled, the tests do not run, or the
# failures of a full run are not exactly the expected ones.
#
# Expected failures: only the two pinned-table checks of ConsensusKeyRotationTableTest
# (DefaultTable_MatchesPinnedTable, DefaultOperatorTable_MatchesPinnedTable), which compare the
# built-in tables with this branch's empty copies.  Anything else is a test or a behavior that depends
# on the table being empty.
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
work="$(mktemp -d "${TMPDIR:-/tmp}/lib9c-filled-table.XXXXXX")"
log="$work.log"
cleanup() {
  git -C "$repo" worktree remove --force "$work" >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT

git -C "$repo" worktree add --detach "$work" HEAD >/dev/null

python3 - "$work" <<'PY'
import sys, pathlib
root = pathlib.Path(sys.argv[1])

def key(n):
    return f'new PrivateKey(Libplanet.Common.ByteUtil.ParseHex("{n:064x}")).PublicKey'

consensus = root / "Lib9c/ValidatorDelegation/ConsensusKeyRotation.cs"
s = consensus.read_text()
old = """        private static readonly ImmutableArray<Entry> DefaultEntries =
            ImmutableArray<Entry>.Empty;"""
new = f"""        private static readonly ImmutableArray<Entry> DefaultEntries = ImmutableArray.Create(
            new Entry({key(0x1001)}.Address, {key(0x1001)}, {key(0x1002)}, {key(0x1003)}.Address, 100L),
            new Entry({key(0x2001)}.Address, {key(0x2001)}, {key(0x2002)}, {key(0x2003)}.Address, 200L));"""
assert old in s, "consensus table"
consensus.write_text(s.replace(old, new))

patch = root / "Lib9c/Action/PatchOperatorRotation.cs"
s = patch.read_text()
old = """        private static readonly ImmutableArray<Entry> DefaultEntries =
            ImmutableArray<Entry>.Empty;"""
new = f"""        private static readonly ImmutableArray<Entry> DefaultEntries = ImmutableArray.Create(
            new Entry({key(0x1001)}.Address, PatchTableSheet.Operator, {key(0x1004)}.Address, {key(0x1005)}.Address, 20000000L, 100L),
            new Entry({key(0x2001)}.Address, PatchTableSheet.Operator, {key(0x2004)}.Address, {key(0x2005)}.Address, 20000000L, 200L));"""
assert old in s, "patch table"
patch.write_text(s.replace(old, new))
PY

# Make sure the tables were filled (the fill above fails the script on its own if a marker
# is not found; this is a second check on the result).
grep -q 'ParseHex("0000000000000000000000000000000000000000000000000000000000001001")' \
  "$work/Lib9c/ValidatorDelegation/ConsensusKeyRotation.cs"
grep -q 'ParseHex("0000000000000000000000000000000000000000000000000000000000001004")' \
  "$work/Lib9c/Action/PatchOperatorRotation.cs"

echo "filled tables in $work; running the tests (log: $log)"
dotnet test "$work/.Lib9c.Tests" --nologo "$@" >"$log" 2>&1 || true
summary="$(grep -E "(통과|실패|Passed|Failed)!" "$log" | tail -1 || true)"
if [[ -z "$summary" ]]; then
  echo "the tests did not run (build failure?): see $log" >&2
  exit 1
fi

failed="$(grep -E "^[[:space:]]+(실패|Failed) " "$log" | sed -E 's/^[[:space:]]+(실패|Failed) //; s/ \[[^]]*\]$//' | sort -u || true)"
expected="$(printf '%s\n' \
  "Lib9c.Tests.ValidatorDelegation.ConsensusKeyRotationTableTest.DefaultOperatorTable_MatchesPinnedTable" \
  "Lib9c.Tests.ValidatorDelegation.ConsensusKeyRotationTableTest.DefaultTable_MatchesPinnedTable" | sort)"
echo "$failed"
echo "$summary"
if [[ $# -gt 0 ]]; then
  echo "(extra dotnet test arguments given: the expected-failure check is skipped)"
  exit 0
fi
if [[ "$failed" != "$expected" ]]; then
  echo "FAIL: the failures are not exactly the two pinned-table checks" >&2
  exit 1
fi
echo "OK: only the two pinned-table checks failed"
