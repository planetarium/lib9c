#!/usr/bin/env bash
# Prints, and optionally judges, the validator consensus key rotation table of a built
# artifact before releasing it.
#
# Usage:
#   dump-rotation-table.sh [--expect <fingerprint>] [--allow-internal] <artifact> [output]
#
#   <artifact>  one of
#               - a plugin zip (e.g. the PAEV zip, before and after uploading it),
#               - a directory that has Lib9c.dll,
#               - a Lib9c.dll; for a headless image, copy it out first:
#                   id=$(docker create <image>)
#                   docker cp "$id":/app ./headless-app && docker rm "$id"
#                   dump-rotation-table.sh --expect <fp> ./headless-app
#                 (the path inside the image may differ; it is the folder with Lib9c.dll).
#   [output]    the report file (default: <artifact>.rotation-table.txt).
#
# Modes:
#   without --expect   dump only: prints the report and exits 0 (also for internal values).
#   --expect <fp>      judge: exits non-zero if the table fingerprint is not <fp>, if a
#                      value of the internal network (its new public keys or reward
#                      recipients) is in the tables, if the artifact has no patch operator
#                      rotation table (built before it), or if a chain of the consensus key
#                      table does not have exactly one patch-operator entry.  Use it for every mainnet artifact,
#                      the zip and the image's Lib9c.dll alike.
#   --allow-internal   with --expect, for an internal (or older) artifact: the fingerprint
#                      is judged, and a value of the mainnet rotation (its new public keys,
#                      reward recipients or new patch operator) must not be in the tables.
#
# Two tables are dumped: the validator consensus key rotation entries ("operator=...") and
# the patch operator rotation entries ("patch-operator chain=... old=... new=... admin=...
# admin-valid-until=... activation=...").  The
# fingerprint covers both.
#
# The report has the artifact's sha256, the number of entries, the table fingerprint (the
# sha256 of the entry lines), one line per entry (operator, old and new public keys, reward
# recipient, activation height) and, when judging, "verdict: PASS" or "verdict: FAIL" with
# the reasons.  The expected fingerprint of a table is the "table fingerprint" line of the
# report of an artifact that has been checked by a person against the key ceremony record;
# the empty table's is e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855.
#
# It runs ConsensusKeyRotationTableTest.DumpArtifactFromEnvironment, which loads the
# artifact's Lib9c.dll in an isolated load context; nothing is sent anywhere.
set -uo pipefail

expect=""
allow_internal=0
args=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --expect)
      [[ $# -ge 2 ]] || { echo "--expect needs a fingerprint" >&2; exit 2; }
      expect="$2"; shift 2 ;;
    --allow-internal)
      allow_internal=1; shift ;;
    -h|--help)
      sed -n '2,40p' "$0"; exit 0 ;;
    *)
      args+=("$1"); shift ;;
  esac
done

if [[ ${#args[@]} -lt 1 || ${#args[@]} -gt 2 ]]; then
  echo "usage: $0 [--expect <fingerprint>] [--allow-internal] <artifact> [output]" >&2
  exit 2
fi
if [[ $allow_internal -eq 1 && -z "$expect" ]]; then
  echo "--allow-internal is only meaningful with --expect" >&2
  exit 2
fi
if [[ ! -e "${args[0]}" ]]; then
  echo "no such artifact: ${args[0]}" >&2
  exit 2
fi

artifact="$(cd "$(dirname "${args[0]}")" && pwd)/$(basename "${args[0]}")"
output="${args[1]:-$artifact.rotation-table.txt}"
case "$output" in
  /*) ;;
  *) output="$(pwd)/$output" ;;
esac
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

verify=0
[[ -n "$expect" ]] && verify=1

rm -f "$output"
LIB9C_ROTATION_TABLE_ARTIFACT="$artifact" \
LIB9C_ROTATION_TABLE_OUT="$output" \
LIB9C_ROTATION_TABLE_VERIFY="$verify" \
LIB9C_ROTATION_TABLE_EXPECT="$expect" \
LIB9C_ROTATION_TABLE_ALLOW_INTERNAL="$allow_internal" \
  dotnet test "$repo/.Lib9c.Tests" \
    --filter "FullyQualifiedName=Lib9c.Tests.ValidatorDelegation.ConsensusKeyRotationTableTest.DumpArtifactFromEnvironment" \
    --nologo >/dev/null 2>&1
status=$?

if [[ ! -s "$output" ]]; then
  echo "no report was written (build or load failure?): $output" >&2
  exit 1
fi

cat "$output"
if [[ $verify -eq 1 ]]; then
  if [[ $status -ne 0 ]] || ! grep -q '^verdict: PASS$' "$output"; then
    echo "FAIL: the rotation table of $artifact did not pass" >&2
    exit 1
  fi
elif [[ $status -ne 0 ]]; then
  echo "the dump test failed: $status" >&2
  exit 1
fi
exit 0
