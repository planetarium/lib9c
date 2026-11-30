import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectIntText,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `UnlockRuneSlot` action.
 */
export type UnlockRuneSlotArgs = {
  /** The avatar whose rune slot is unlocked. */
  avatarAddress: Address;
  /** The rune slot to unlock (the same index in every battle type). */
  slotIndex: number;
} & GameActionArgs;

/**
 * The `UnlockRuneSlot` action (`unlock_rune_slot`) unlocks a rune slot of
 * every battle type, paying NCG or crystal (by the slot's type) from the
 * agent. `values` is `{"id": Guid, "a": Address, "s": int}`; the int is text.
 */
export class UnlockRuneSlot extends GameAction {
  protected readonly type_id: string = "unlock_rune_slot";

  public readonly avatarAddress: Address;
  public readonly slotIndex: number;

  constructor({ avatarAddress, slotIndex, id }: UnlockRuneSlotArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.slotIndex = slotIndex;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["s", this.slotIndex.toString()],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `unlock_rune_slot` action
   * (`UnlockRuneSlot.LoadPlainValueInternal`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): UnlockRuneSlot {
    const what = "unlock_rune_slot";
    const { values: d, id } = expectGameActionRecord(values, ["a", "s"], what);
    return new UnlockRuneSlot({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      slotIndex: expectIntText(d.get("s"), `${what}.s`),
    });
  }
}
