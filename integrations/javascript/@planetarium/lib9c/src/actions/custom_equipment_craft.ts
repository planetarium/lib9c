import type { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import { expectAddress, expectList } from "../decoding.js";
import { expectDistinct, expectInt32 } from "../integer_fields.js";
import { PolymorphicAction } from "./common.js";

/**
 * One craft of a `CustomEquipmentCraft` action (lib9c `CustomCraftData`).
 */
export type CustomCraftData = {
  /** A `CustomEquipmentCraftRecipeSheet` id. */
  recipeId: number;
  /** The combination slot the crafted equipment occupies. */
  slotIndex: number;
  /** A `CustomEquipmentCraftIconSheet` icon id, or `0` for a random icon. */
  iconId: number;
};

/**
 * The arguments of the `CustomEquipmentCraft` action.
 */
export type CustomEquipmentCraftArgs = {
  avatarAddress: Address;
  craftList: readonly CustomCraftData[];
};

/**
 * The `CustomEquipmentCraft` action (`custom_equipment_craft`). Each craft
 * pays NCG and materials (calculated from the sheets and the avatar's
 * relationship) and makes one equipment in the given combination slot.
 *
 * Unlike most actions it is an `ActionBase`, not a `GameAction`: `values` is a
 * list `[avatarAddress, [[recipeId, slotIndex, iconId], ...]]` (numbers are
 * Integers) and there is no `id`.
 */
export class CustomEquipmentCraft extends PolymorphicAction {
  protected readonly type_id: string = "custom_equipment_craft";

  public readonly avatarAddress: Address;
  public readonly craftList: readonly CustomCraftData[];

  constructor({ avatarAddress, craftList }: CustomEquipmentCraftArgs) {
    super();

    this.avatarAddress = avatarAddress;
    this.craftList = craftList.map((c) => ({ ...c }));
  }

  protected plain_value(): Value {
    return [
      this.avatarAddress.toBytes(),
      this.craftList.map((c) => [
        BigInt(c.recipeId),
        BigInt(c.slotIndex),
        BigInt(c.iconId),
      ]),
    ];
  }

  /**
   * Strictly decodes the `values` of a `custom_equipment_craft` action.
   * Slot indices must be distinct (lib9c refuses duplicates in `Execute`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): CustomEquipmentCraft {
    const what = "custom_equipment_craft.values";
    const list = expectList(values, what, { length: 2 });
    const craftList = expectList(list[1], `${what}[1]`).map((v, i) => {
      const w = `${what}[1][${i}]`;
      const l = expectList(v, w, { length: 3 });
      return {
        recipeId: expectInt32(l[0], `${w}.recipeId`),
        slotIndex: expectInt32(l[1], `${w}.slotIndex`),
        iconId: expectInt32(l[2], `${w}.iconId`),
      };
    });
    expectDistinct(craftList, (c) => c.slotIndex, `${what}[1] slotIndex`);
    return new CustomEquipmentCraft({
      avatarAddress: expectAddress(list[0], `${what}[0]`),
      craftList,
    });
  }
}
