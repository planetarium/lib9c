import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import { expectAddress, expectGameActionRecord } from "../decoding.js";
import { expectInt32 } from "../integer_fields.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `UnlockCombinationSlot` action.
 */
export type UnlockCombinationSlotArgs = {
  avatarAddress: Address;
  /** The combination slot to unlock. */
  slotIndex: number;
} & GameActionArgs;

/**
 * The `UnlockCombinationSlot` action (`unlock_combination_slot`). Unlocks a
 * combination slot, paying its `UnlockCombinationSlotCostSheet` price
 * (CRYSTAL, golden dust, ruby dust and/or NCG). `values` is
 * `{"id": Guid, "a": avatarAddress, "s": slotIndex}` where `s` is an Integer.
 */
export class UnlockCombinationSlot extends GameAction {
  protected readonly type_id: string = "unlock_combination_slot";

  public readonly avatarAddress: Address;
  public readonly slotIndex: number;

  constructor({ avatarAddress, slotIndex, id }: UnlockCombinationSlotArgs) {
    super({ id });

    this.avatarAddress = avatarAddress;
    this.slotIndex = slotIndex;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["s", BigInt(this.slotIndex)],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `unlock_combination_slot` action.
   * @throws ActionDecodeError
   */
  static decode(values: Value): UnlockCombinationSlot {
    const what = "unlock_combination_slot.values";
    const { values: d, id } = expectGameActionRecord(values, ["a", "s"], what);
    return new UnlockCombinationSlot({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      slotIndex: expectInt32(d.get("s"), `${what}.s`),
    });
  }
}
