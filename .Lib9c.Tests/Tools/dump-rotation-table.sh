#!/usr/bin/env bash
# Prints the validator consensus key rotation table of a built artifact so that a person can
# compare it with the intended table before releasing the artifact.
#
#   .Lib9c.Tests/Tools/dump-rotation-table.sh <plugin zip | directory | Lib9c.dll> [output]
#
# The report has the artifact's sha256, the number of entries, a table fingerprint and one
# line per entry (operator, old and new public keys, reward recipient, activation height).
# It runs ConsensusKeyRotationTableTest.DumpArtifactFromEnvironment, which loads the
# artifact's Lib9c.dll in an isolated load context; nothing is sent anywhere.
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "usage: $0 <plugin zip | directory | Lib9c.dll> [output]" >&2
  exit 2
fi

artifact="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
output="${2:-$artifact.rotation-table.txt}"
case "$output" in
  /*) ;;
  *) output="$(pwd)/$output" ;;
esac
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

rm -f "$output"
LIB9C_ROTATION_TABLE_ARTIFACT="$artifact" LIB9C_ROTATION_TABLE_OUT="$output" \
  dotnet test "$repo/.Lib9c.Tests" \
    --filter "FullyQualifiedName=Lib9c.Tests.ValidatorDelegation.ConsensusKeyRotationTableTest.DumpArtifactFromEnvironment" \
    --nologo >/dev/null

if [[ ! -s "$output" ]]; then
  echo "no report was written: $output" >&2
  exit 1
fi

cat "$output"
