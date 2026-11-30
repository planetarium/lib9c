import type { Value } from "@planetarium/bencodex";
import { expectIntText, expectList, fail } from "../decoding.js";

/**
 * A rune equipped in a rune slot (lib9c `Nekoyume.Action.RuneSlotInfo`),
 * serialized as `[Text slotIndex, Text runeId]` (`int.Serialize()` is text).
 */
export class RuneSlotInfo {
  public readonly slotIndex: bigint;
  public readonly runeId: bigint;

  constructor(slotIndex: bigint, runeId: bigint) {
    this.slotIndex = slotIndex;
    this.runeId = runeId;
  }

  public serialize(): Value[] {
    return [this.slotIndex.toString(), this.runeId.toString()];
  }

  static deserialize(data: {
    slotIndex: string;
    runeId: string;
  }): RuneSlotInfo {
    return new RuneSlotInfo(BigInt(data.slotIndex), BigInt(data.runeId));
  }

  /**
   * Strictly decodes one serialized rune slot: exactly two canonical int32
   * texts. (lib9c reads `[0]` and `[1]` and ignores any further element.)
   * @throws ActionDecodeError
   */
  static decode(v: Value | undefined, what = "runeSlotInfo"): RuneSlotInfo {
    const list = expectList(v, what, { length: 2 });
    return new RuneSlotInfo(
      BigInt(expectIntText(list[0], `${what}[0]`)),
      BigInt(expectIntText(list[1], `${what}[1]`)),
    );
  }
}

/**
 * Sorted by slot index (stable), as lib9c serializes rune slot lists
 * (`RuneInfos.OrderBy(x => x.SlotIndex)`).
 */
export function sortRuneSlotInfos(
  runeInfos: readonly RuneSlotInfo[],
): RuneSlotInfo[] {
  return [...runeInfos].sort((a, b) =>
    a.slotIndex < b.slotIndex ? -1 : a.slotIndex > b.slotIndex ? 1 : 0,
  );
}

/**
 * A rune slot list as lib9c serializes it: sorted by slot index, and with no
 * slot index twice (lib9c `RuneSlotState.UpdateSlot` refuses duplicates).
 * @throws ActionDecodeError
 */
export function decodeRuneSlotInfos(
  v: Value | undefined,
  what: string,
): RuneSlotInfo[] {
  const runeInfos = expectList(v, what).map((r, i) =>
    RuneSlotInfo.decode(r, `${what}[${i}]`),
  );
  for (let i = 1; i < runeInfos.length; i++) {
    const prev = runeInfos[i - 1].slotIndex;
    const cur = runeInfos[i].slotIndex;
    if (prev === cur) fail(`${what}: duplicate slot index`);
    if (prev > cur) fail(`${what}: not in the canonical (sorted) order`);
  }
  return runeInfos;
}
