import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectInt32Integer,
} from "../decoding.js";
import { decodeGuidList, sortGuids } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type SweepAdventureBossArgs = {
  /** The current adventure boss season. */
  season: bigint;
  /** The explorer avatar. */
  avatarAddress: Address;
  /** Costume item ids to equip. */
  costumes: Uint8Array[];
  /** Equipment item ids to equip. */
  equipments: Uint8Array[];
  /** Runes to equip, by slot. */
  runeInfos: RuneSlotInfo[];
} & GameActionArgs;

/**
 * The `sweep_adventure_boss` action (lib9c
 * `Nekoyume.Action.AdventureBoss.SweepAdventureBoss`): sweeps the cleared
 * adventure boss floors, spending `floor × SweepAp` AP potions.
 *
 * Guid lists are serialized sorted and rune slots by slot index, as lib9c does.
 */
export class SweepAdventureBoss extends GameAction {
  protected readonly type_id: string = "sweep_adventure_boss";

  public readonly season: bigint;
  public readonly avatarAddress: Address;
  public readonly costumes: Uint8Array[];
  public readonly equipments: Uint8Array[];
  public readonly runeInfos: RuneSlotInfo[];

  constructor({
    season,
    avatarAddress,
    costumes,
    equipments,
    runeInfos,
    id,
  }: SweepAdventureBossArgs) {
    super({ id });
    this.season = season;
    this.avatarAddress = avatarAddress;
    this.costumes = costumes;
    this.equipments = equipments;
    this.runeInfos = runeInfos;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["s", this.season],
      ["a", this.avatarAddress.toBytes()],
      ["c", sortGuids(this.costumes)],
      ["e", sortGuids(this.equipments)],
      ["r", sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize())],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `sweep_adventure_boss` action: exactly
   * `id`, `s` (Integer, int32), `a` (Address), `c` and `e` (sorted Guid
   * lists, no duplicates) and `r` (rune slots, sorted by slot, no duplicate
   * slot).
   * @throws ActionDecodeError
   */
  static decode(v: Value): SweepAdventureBoss {
    const what = "sweep_adventure_boss";
    const { values: d, id } = expectGameActionRecord(
      v,
      ["s", "a", "c", "e", "r"],
      what,
    );
    return new SweepAdventureBoss({
      id,
      season: BigInt(expectInt32Integer(d.get("s"), `${what}.s`)),
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      costumes: decodeGuidList(d.get("c"), `${what}.c`, { sorted: true }),
      equipments: decodeGuidList(d.get("e"), `${what}.e`, { sorted: true }),
      runeInfos: decodeRuneSlotInfos(d.get("r"), `${what}.r`),
    });
  }
}
