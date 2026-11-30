import type { Value } from "@planetarium/bencodex";
import { expectGuid, expectList, fail } from "../decoding.js";

/**
 * The byte positions of a .NET `Guid.ToByteArray()` in the order .NET
 * `Guid.CompareTo` compares them: `_a` (uint, little-endian bytes 0-3),
 * `_b` and `_c` (ushort, little-endian bytes 4-5 and 6-7), then bytes 8-15,
 * each compared unsigned. This is the lexicographic order of the canonical
 * `xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx` string.
 */
const GUID_COMPARE_ORDER = [
  3, 2, 1, 0, 5, 4, 7, 6, 8, 9, 10, 11, 12, 13, 14, 15,
];

/**
 * Compares two Guids (`Guid.ToByteArray()` bytes) the way .NET
 * `Guid.CompareTo` does, i.e. the order lib9c's `OrderBy(guid)` produces.
 * Returns -1, 0 or 1.
 */
export function compareGuid(a: Uint8Array, b: Uint8Array): number {
  for (const i of GUID_COMPARE_ORDER) {
    if (a[i] !== b[i]) return a[i] < b[i] ? -1 : 1;
  }
  return 0;
}

/** A sorted copy, as lib9c serializes `OrderBy(guid)` lists. */
export function sortGuids(guids: readonly Uint8Array[]): Uint8Array[] {
  return [...guids].sort(compareGuid);
}

/**
 * A list of Guids (Binary 16 each) without duplicates. With `sorted`, it must
 * also be in the order lib9c serializes it (`OrderBy(guid)`), so a list lib9c
 * would have written differently is refused.
 * @throws ActionDecodeError
 */
export function decodeGuidList(
  v: Value | undefined,
  what: string,
  { sorted }: { sorted: boolean },
): Uint8Array[] {
  const guids = expectList(v, what).map((g, i) =>
    expectGuid(g, `${what}[${i}]`),
  );
  if (sorted) {
    for (let i = 1; i < guids.length; i++) {
      const c = compareGuid(guids[i - 1], guids[i]);
      if (c === 0) fail(`${what}: duplicate id`);
      if (c > 0) fail(`${what}: not in the canonical (sorted) order`);
    }
  } else {
    for (let i = 0; i < guids.length; i++) {
      for (let j = 0; j < i; j++) {
        if (compareGuid(guids[i], guids[j]) === 0)
          fail(`${what}: duplicate id`);
      }
    }
  }
  return guids;
}
