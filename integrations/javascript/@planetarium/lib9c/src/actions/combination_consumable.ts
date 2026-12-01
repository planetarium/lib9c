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
 * The arguments of the `CombinationConsumable` action.
 */
export type CombinationConsumableArgs = {
  /** The avatar that crafts. */
  avatarAddress: Address;
  /** The combination slot. */
  slotIndex: number;
  /** The consumable recipe. */
  recipeId: number;
} & GameActionArgs;

/**
 * The `CombinationConsumable` action crafts a consumable (food).
 */
export class CombinationConsumable extends GameAction {
  protected readonly type_id: string = "combination_consumable9";

  public readonly avatarAddress: Address;
  public readonly slotIndex: number;
  public readonly recipeId: number;

  constructor({
    avatarAddress,
    slotIndex,
    recipeId,
    id,
  }: CombinationConsumableArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.slotIndex = slotIndex;
    this.recipeId = recipeId;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["s", this.slotIndex.toString()],
      ["r", this.recipeId.toString()],
    ]);
  }

  /**
   * Strictly decode the `values` of a `combination_consumable9` action
   * (`CombinationConsumable.LoadPlainValueInternal`): exactly `id`, `a`, `s`,
   * `r`.
   * @throws ActionDecodeError
   */
  static decode(values: Value): CombinationConsumable {
    const what = "combination_consumable9";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "s", "r"],
      what,
    );
    return new CombinationConsumable({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      slotIndex: expectIntText(d.get("s"), `${what}.s`),
      recipeId: expectIntText(d.get("r"), `${what}.r`),
    });
  }
}
