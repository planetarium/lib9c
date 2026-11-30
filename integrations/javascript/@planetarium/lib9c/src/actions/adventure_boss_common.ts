import type { Value } from "@planetarium/bencodex";
import {
  expectGuid,
  expectIntText,
  expectInteger,
  expectList,
  fail,
} from "../decoding.js";
import { RuneSlotInfo } from "../models/rune_slot_info.js";

/**
 * Helpers shared by the adventure boss actions
 * (`Lib9c/Action/AdventureBoss/*.cs`).
 */

const INT32_MIN = -2147483648n;
const INT32_MAX = 2147483647n;

/**
 * A Bencodex `Integer` read into a C# `int` (`(Integer)plainValue[...]`),
 * which throws `OverflowException` outside the int32 range.
 * @throws ActionDecodeError
 */
export function expectInt32Integer(v: Value | undefined, what: string): bigint {
  const n = expectInteger(v, what);
  if (n < INT32_MIN || n > INT32_MAX) fail(`${what}: out of range`);
  return n;
}

/**
 * The byte positions of a .NET `Guid.ToByteArray()` in the order .NET
 * `Guid.CompareTo` compares them: `_a` (uint, little-endian bytes 0-3),
 * `_b` and `_c` (ushort, little-endian bytes 4-5 and 6-7), then bytes 8-15.
 */
const GUID_COMPARE_ORDER = [
  3, 2, 1, 0, 5, 4, 7, 6, 8, 9, 10, 11, 12, 13, 14, 15,
];

/** Compares two Guids (`Guid.ToByteArray()` order) like .NET `Guid.CompareTo`. */
export function compareGuid(a: Uint8Array, b: Uint8Array): number {
  for (const i of GUID_COMPARE_ORDER) {
    if (a[i] !== b[i]) return a[i] - b[i];
  }
  return 0;
}

/** A sorted copy, as lib9c serializes `List<Guid>.OrderBy(i => i)`. */
export function sortGuids(guids: readonly Uint8Array[]): Uint8Array[] {
  return [...guids].sort(compareGuid);
}

/**
 * A Guid list as lib9c serializes it (`OrderBy(i => i)`): every element a
 * 16-byte Binary, sorted, and no id twice.
 * @throws ActionDecodeError
 */
export function decodeSortedGuidList(
  v: Value | undefined,
  what: string,
): Uint8Array[] {
  const guids = expectList(v, what).map((g, i) =>
    expectGuid(g, `${what}[${i}]`),
  );
  for (let i = 1; i < guids.length; i++) {
    const c = compareGuid(guids[i - 1], guids[i]);
    if (c === 0) fail(`${what}: duplicate id`);
    if (c > 0) fail(`${what}: not in the canonical (sorted) order`);
  }
  return guids;
}

/** Sorted by slot index, as lib9c serializes `RuneInfos.OrderBy(x => x.SlotIndex)`. */
export function sortRuneSlotInfos(
  runeInfos: readonly RuneSlotInfo[],
): RuneSlotInfo[] {
  return [...runeInfos].sort((a, b) =>
    a.slotIndex < b.slotIndex ? -1 : a.slotIndex > b.slotIndex ? 1 : 0,
  );
}

/**
 * A rune slot list as lib9c serializes it: each element exactly
 * `[Text slotIndex, Text runeId]` (lib9c reads `[0]`, `[1]` and ignores the
 * rest), sorted by slot index, and no slot index twice (lib9c
 * `RuneSlotState.UpdateSlot` refuses duplicates).
 * @throws ActionDecodeError
 */
export function decodeRuneSlotInfos(
  v: Value | undefined,
  what: string,
): RuneSlotInfo[] {
  const runeInfos = expectList(v, what).map((r, i) => {
    const pair = expectList(r, `${what}[${i}]`, { length: 2 });
    return new RuneSlotInfo(
      BigInt(expectIntText(pair[0], `${what}[${i}][0]`)),
      BigInt(expectIntText(pair[1], `${what}[${i}][1]`)),
    );
  });
  for (let i = 1; i < runeInfos.length; i++) {
    const prev = runeInfos[i - 1].slotIndex;
    const cur = runeInfos[i].slotIndex;
    if (prev === cur) fail(`${what}: duplicate slot index`);
    if (prev > cur) fail(`${what}: not in the canonical (sorted) order`);
  }
  return runeInfos;
}
