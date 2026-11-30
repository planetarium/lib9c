// Loadout helpers (item Guid lists and rune slots) shared by the battle-like
// actions of the arena group: battle, infinite_tower_battle and
// event_dungeon_battle_sweep. lib9c serializes these lists sorted
// (`OrderBy(guid)`, `OrderBy(SlotIndex)`), so only that order is canonical.
import type { Value } from "@planetarium/bencodex";
import { expectGuid, expectIntText, expectList, fail } from "../decoding.js";
import { RuneSlotInfo } from "../models/rune_slot_info.js";

// `Guid.ToByteArray()` stores the first three fields little-endian; .NET
// `Guid.CompareTo` compares them as unsigned numbers, then bytes 8..15.
const GUID_COMPARE_ORDER = [
  3, 2, 1, 0, 5, 4, 7, 6, 8, 9, 10, 11, 12, 13, 14, 15,
];

/** .NET `Guid.CompareTo` over `Guid.ToByteArray()` bytes. */
export function compareGuidBytes(a: Uint8Array, b: Uint8Array): number {
  for (const i of GUID_COMPARE_ORDER) {
    if (a[i] !== b[i]) return a[i] < b[i] ? -1 : 1;
  }
  return 0;
}

/** `guids.OrderBy(g => g).Select(g => g.Serialize())`. */
export function encodeSortedGuids(guids: readonly Uint8Array[]): Value[] {
  return [...guids].sort(compareGuidBytes);
}

/** `runeInfos.OrderBy(x => x.SlotIndex).Select(x => x.Serialize())`. */
export function encodeSortedRuneInfos(
  runeInfos: readonly RuneSlotInfo[],
): Value[] {
  return [...runeInfos]
    .sort((a, b) =>
      a.slotIndex < b.slotIndex ? -1 : a.slotIndex > b.slotIndex ? 1 : 0,
    )
    .map((r) => r.serialize());
}

/**
 * A list of item Guids in lib9c's canonical (sorted) order. Duplicates are
 * refused: lib9c rejects a repeated equipment or costume when it executes,
 * and a repeated id would be shown to the user twice.
 */
export function decodeSortedGuids(
  v: Value | undefined,
  what: string,
): Uint8Array[] {
  const guids = expectList(v, what).map((g, i) =>
    expectGuid(g, `${what}[${i}]`),
  );
  for (let i = 1; i < guids.length; i++) {
    if (compareGuidBytes(guids[i - 1], guids[i]) >= 0) {
      fail(`${what}: not strictly sorted (unsorted or duplicate id)`);
    }
  }
  return guids;
}

/**
 * Rune slots: `[[Text slotIndex, Text runeId], ...]`, sorted by slot index.
 * A repeated slot index is refused (lib9c throws
 * `DuplicatedRuneSlotIndexException` when it executes).
 */
export function decodeSortedRuneInfos(
  v: Value | undefined,
  what: string,
): RuneSlotInfo[] {
  const infos = expectList(v, what).map((x, i) => {
    const pair = expectList(x, `${what}[${i}]`, { length: 2 });
    return new RuneSlotInfo(
      BigInt(expectIntText(pair[0], `${what}[${i}].slotIndex`)),
      BigInt(expectIntText(pair[1], `${what}[${i}].runeId`)),
    );
  });
  for (let i = 1; i < infos.length; i++) {
    if (infos[i - 1].slotIndex >= infos[i].slotIndex) {
      fail(`${what}: slot indexes not strictly ascending`);
    }
  }
  return infos;
}
