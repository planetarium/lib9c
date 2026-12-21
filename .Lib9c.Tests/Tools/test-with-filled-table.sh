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
# Expected failures: only the two pinned-table checks of ConsensusKeyRotationTableTest
# (DefaultTable_MatchesPinnedTable, DefaultOperatorTable_MatchesPinnedTable), which compare the
# built-in tables with this branch's empty copies.  Anything else is a test or a behavior that depends
# on the table being empty.
set -uo pipefail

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

echo "filled tables in $work; running the tests (log: $log)"
dotnet test "$work/.Lib9c.Tests" --nologo "$@" >"$log" 2>&1
status=$?
grep -E "^\s+(실패|Failed) " "$log" | sed -E 's/ \[[0-9]+ m?s\]$//' | sort -u
grep -E "(통과|실패|Passed|Failed)!" "$log" | tail -1
exit $status
