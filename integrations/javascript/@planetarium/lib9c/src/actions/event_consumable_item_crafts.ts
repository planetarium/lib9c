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
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `EventConsumableItemCrafts` action.
 */
export type EventConsumableItemCraftsArgs = {
  avatarAddress: Address;
  /** An `EventScheduleSheet` id. */
  eventScheduleId: number;
  /** An `EventConsumableItemRecipeSheet` id. */
  eventConsumableItemRecipeId: number;
  /** The combination slot the crafted consumable occupies. */
  slotIndex: number;
} & GameActionArgs;

/**
 * The `EventConsumableItemCrafts` action (`event_consumable_item_crafts2`).
 * Crafts an event consumable in a combination slot, paying the recipe's
 * materials and action points. `values` is
 * `{"id": Guid, "l": [avatarAddress, scheduleId, recipeId, slotIndex]}` where
 * the numbers are decimal Text.
 */
export class EventConsumableItemCrafts extends GameAction {
  protected readonly type_id: string = "event_consumable_item_crafts2";

  public readonly avatarAddress: Address;
  public readonly eventScheduleId: number;
  public readonly eventConsumableItemRecipeId: number;
  public readonly slotIndex: number;

  constructor({
    avatarAddress,
    eventScheduleId,
    eventConsumableItemRecipeId,
    slotIndex,
    id,
  }: EventConsumableItemCraftsArgs) {
    super({ id });

    this.avatarAddress = avatarAddress;
    this.eventScheduleId = eventScheduleId;
    this.eventConsumableItemRecipeId = eventConsumableItemRecipeId;
    this.slotIndex = slotIndex;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      [
        "l",
        [
          this.avatarAddress.toBytes(),
          this.eventScheduleId.toString(),
          this.eventConsumableItemRecipeId.toString(),
          this.slotIndex.toString(),
        ],
      ],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `event_consumable_item_crafts2`
   * action. `l` must have exactly 4 elements (lib9c ignores extras).
   * @throws ActionDecodeError
   */
  static decode(values: Value): EventConsumableItemCrafts {
    const what = "event_consumable_item_crafts2.values";
    const { values: d, id } = expectGameActionRecord(values, ["l"], what);
    const l = expectList(d.get("l"), `${what}.l`, { length: 4 });
    return new EventConsumableItemCrafts({
      id,
      avatarAddress: expectAddress(l[0], `${what}.l[0]`),
      eventScheduleId: expectIntText(l[1], `${what}.l[1]`),
      eventConsumableItemRecipeId: expectIntText(l[2], `${what}.l[2]`),
      slotIndex: expectIntText(l[3], `${what}.l[3]`),
    });
  }
}
