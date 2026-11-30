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
  expectList,
} from "../decoding.js";
import { expectDistinct } from "../integer_fields.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `UnlockEquipmentRecipe` action.
 */
export type UnlockEquipmentRecipeArgs = {
  /** `EquipmentItemRecipeSheet` ids to unlock. */
  recipeIds: readonly number[];
  avatarAddress: Address;
} & GameActionArgs;

/**
 * The `UnlockEquipmentRecipe` action (`unlock_equipment_recipe2`). Unlocks
 * equipment recipes, paying the sum of their `CRYSTAL` costs. `values` is
 * `{"id": Guid, "r": [recipeId...], "a": avatarAddress}` where the ids are
 * decimal Text.
 */
export class UnlockEquipmentRecipe extends GameAction {
  protected readonly type_id: string = "unlock_equipment_recipe2";

  public readonly recipeIds: readonly number[];
  public readonly avatarAddress: Address;

  constructor({ recipeIds, avatarAddress, id }: UnlockEquipmentRecipeArgs) {
    super({ id });

    this.recipeIds = [...recipeIds];
    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["r", this.recipeIds.map((i) => i.toString())],
      ["a", this.avatarAddress.toBytes()],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `unlock_equipment_recipe2` action.
   * Recipe ids must be distinct: lib9c unlocks a repeated id once but
   * charges its CRYSTAL cost once per occurrence.
   * @throws ActionDecodeError
   */
  static decode(values: Value): UnlockEquipmentRecipe {
    const what = "unlock_equipment_recipe2.values";
    const { values: d, id } = expectGameActionRecord(values, ["r", "a"], what);
    const recipeIds = expectList(d.get("r"), `${what}.r`).map((v, i) =>
      expectIntText(v, `${what}.r[${i}]`),
    );
    expectDistinct(recipeIds, (r) => r, `${what}.r`);
    return new UnlockEquipmentRecipe({
      id,
      recipeIds,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
    });
  }
}
