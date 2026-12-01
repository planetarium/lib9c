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
  expectInt32Integer,
  expectIntText,
} from "../decoding.js";
import { decodeGuidList, sortGuids } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type ExploreAdventureBossArgs = {
  /** The current adventure boss season. */
  season: bigint;
  /** The explorer avatar. */
  avatarAddress: Address;
  /** Costume item ids to equip. */
  costumes: Uint8Array[];
  /** Equipment item ids to equip. */
  equipments: Uint8Array[];
  /** Consumable item ids used (and consumed) on the first floor played. */
  foods: Uint8Array[];
  /** Runes to equip, by slot. */
  runeInfos: RuneSlotInfo[];
  /** An optional stage buff id. */
  stageBuffId?: bigint | null;
} & GameActionArgs;

/**
 * The `explore_adventure_boss` action (lib9c
 * `Nekoyume.Action.AdventureBoss.ExploreAdventureBoss`): plays the unlocked
 * adventure boss floors, spending AP potions per floor.
 *
 * Guid lists are serialized sorted and rune slots by slot index, as lib9c does.
 */
export class ExploreAdventureBoss extends GameAction {
  protected readonly type_id: string = "explore_adventure_boss";

  public readonly season: bigint;
  public readonly avatarAddress: Address;
  public readonly costumes: Uint8Array[];
  public readonly equipments: Uint8Array[];
  public readonly foods: Uint8Array[];
  public readonly runeInfos: RuneSlotInfo[];
  public readonly stageBuffId: bigint | null;

  constructor({
    season,
    avatarAddress,
    costumes,
    equipments,
    foods,
    runeInfos,
    stageBuffId,
    id,
  }: ExploreAdventureBossArgs) {
    super({ id });
    this.season = season;
    this.avatarAddress = avatarAddress;
    this.costumes = costumes;
    this.equipments = equipments;
    this.foods = foods;
    this.runeInfos = runeInfos;
    this.stageBuffId = stageBuffId ?? null;
  }

  protected plain_value_internal(): Dictionary {
    const params: [string, Value][] = [
      ["season", this.season],
      ["avatarAddress", this.avatarAddress.toBytes()],
      ["costumes", sortGuids(this.costumes)],
      ["equipments", sortGuids(this.equipments)],
      ["r", sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize())],
      ["foods", sortGuids(this.foods)],
    ];
    if (this.stageBuffId !== null) {
      params.push(["stageBuffId", this.stageBuffId.toString()]);
    }
    return new BencodexDictionary(params);
  }

  /**
   * Strictly decodes the `values` of an `explore_adventure_boss` action:
   * exactly `id`, `season` (Integer, int32), `avatarAddress`, `costumes`,
   * `equipments`, `foods` (sorted Guid lists, no duplicates), `r` (rune
   * slots, sorted by slot, no duplicate slot) and, only when present,
   * `stageBuffId` (int Text; a Null value is refused since lib9c would
   * re-serialize it without the key).
   * @throws ActionDecodeError
   */
  static decode(v: Value): ExploreAdventureBoss {
    const what = "explore_adventure_boss";
    const keys = [
      "season",
      "avatarAddress",
      "costumes",
      "equipments",
      "r",
      "foods",
    ];
    if (expectDictionary(v, what).has("stageBuffId")) keys.push("stageBuffId");
    const { values: d, id } = expectGameActionRecord(v, keys, what);
    return new ExploreAdventureBoss({
      id,
      season: BigInt(expectInt32Integer(d.get("season"), `${what}.season`)),
      avatarAddress: expectAddress(
        d.get("avatarAddress"),
        `${what}.avatarAddress`,
      ),
      costumes: decodeGuidList(d.get("costumes"), `${what}.costumes`, {
        sorted: true,
      }),
      equipments: decodeGuidList(d.get("equipments"), `${what}.equipments`, {
        sorted: true,
      }),
      foods: decodeGuidList(d.get("foods"), `${what}.foods`, { sorted: true }),
      runeInfos: decodeRuneSlotInfos(d.get("r"), `${what}.r`),
      stageBuffId: d.has("stageBuffId")
        ? BigInt(expectIntText(d.get("stageBuffId"), `${what}.stageBuffId`))
        : null,
    });
  }
}
