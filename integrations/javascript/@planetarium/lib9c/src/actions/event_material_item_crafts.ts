import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectDictionary,
  expectGameActionRecord,
  expectIntText,
  expectList,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `EventMaterialItemCrafts` action.
 */
export type EventMaterialItemCraftsArgs = {
  avatarAddress: Address;
  /** An `EventScheduleSheet` id. */
  eventScheduleId: number;
  /** An `EventMaterialItemRecipeSheet` id. */
  eventMaterialItemRecipeId: number;
  /**
   * `MaterialItemSheet` id → count. Every entry is removed from the
   * inventory, even one the recipe does not require.
   */
  materialsToUse: ReadonlyMap<number, number>;
} & GameActionArgs;

/**
 * The `EventMaterialItemCrafts` action (`event_material_item_crafts2`).
 * Burns the given materials and gives the recipe's result material.
 * `values` is `{"id": Guid, "l": [avatarAddress, scheduleId, recipeId,
 * {materialId: count}]}` where the numbers (and the dictionary keys) are
 * decimal Text.
 */
export class EventMaterialItemCrafts extends GameAction {
  protected readonly type_id: string = "event_material_item_crafts2";

  public readonly avatarAddress: Address;
  public readonly eventScheduleId: number;
  public readonly eventMaterialItemRecipeId: number;
  public readonly materialsToUse: ReadonlyMap<number, number>;

  constructor({
    avatarAddress,
    eventScheduleId,
    eventMaterialItemRecipeId,
    materialsToUse,
    id,
  }: EventMaterialItemCraftsArgs) {
    super({ id });

    this.avatarAddress = avatarAddress;
    this.eventScheduleId = eventScheduleId;
    this.eventMaterialItemRecipeId = eventMaterialItemRecipeId;
    this.materialsToUse = new Map(materialsToUse);
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      [
        "l",
        [
          this.avatarAddress.toBytes(),
          this.eventScheduleId.toString(),
          this.eventMaterialItemRecipeId.toString(),
          new BencodexDictionary(
            [...this.materialsToUse].map(([k, v]) => [
              k.toString(),
              v.toString(),
            ]),
          ),
        ],
      ],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `event_material_item_crafts2`
   * action. `l` must have exactly 4 elements (lib9c ignores extras), the
   * material dictionary must have canonical int Text keys and values, and
   * every count must be at least 1 (lib9c fails the craft otherwise).
   * @throws ActionDecodeError
   */
  static decode(values: Value): EventMaterialItemCrafts {
    const what = "event_material_item_crafts2.values";
    const { values: d, id } = expectGameActionRecord(values, ["l"], what);
    const l = expectList(d.get("l"), `${what}.l`, { length: 4 });
    const m = expectDictionary(l[3], `${what}.l[3]`);
    const materialsToUse = new Map<number, number>();
    for (const [k, v] of m.entries()) {
      if (typeof k !== "string") fail(`${what}.l[3]: expected a text key`);
      const materialId = expectIntText(k, `${what}.l[3] key`);
      if (materialsToUse.has(materialId)) {
        fail(`${what}.l[3]: duplicate material ${materialId}`);
      }
      materialsToUse.set(
        materialId,
        expectIntText(v, `${what}.l[3][${k}]`, { min: 1 }),
      );
    }
    return new EventMaterialItemCrafts({
      id,
      avatarAddress: expectAddress(l[0], `${what}.l[0]`),
      eventScheduleId: expectIntText(l[1], `${what}.l[1]`),
      eventMaterialItemRecipeId: expectIntText(l[2], `${what}.l[2]`),
      materialsToUse,
    });
  }
}
