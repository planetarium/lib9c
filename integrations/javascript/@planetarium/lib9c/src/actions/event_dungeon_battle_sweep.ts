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
import { decodeGuidList, sortGuids } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

/** `EventDungeonBattleSweep.MaxPlayCount`. */
export const EVENT_DUNGEON_SWEEP_MAX_PLAY_COUNT = 100;

export type EventDungeonBattleSweepArgs = {
  avatarAddress: Address;
  eventScheduleId: bigint;
  eventDungeonId: bigint;
  eventDungeonStageId: bigint;
  equipments: Array<Uint8Array>;
  costumes: Array<Uint8Array>;
  foods: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
  /** Number of event dungeon tickets to use (1..100). */
  playCount: bigint;
} & GameActionArgs;

/**
 * Sweeps an already cleared event dungeon stage `playCount` times
 * (`Lib9c/Action/EventDungeonBattleSweep.cs`). Uses `playCount` tickets and
 * never buys any. `values` is `{l: [9 positional elements], id}`.
 */
export class EventDungeonBattleSweep extends GameAction {
  protected readonly type_id: string = "event_dungeon_battle_sweep";

  public readonly avatarAddress: Address;
  public readonly eventScheduleId: bigint;
  public readonly eventDungeonId: bigint;
  public readonly eventDungeonStageId: bigint;
  public readonly equipments: Array<Uint8Array>;
  public readonly costumes: Array<Uint8Array>;
  public readonly foods: Array<Uint8Array>;
  public readonly runeInfos: Array<RuneSlotInfo>;
  public readonly playCount: bigint;

  constructor({
    avatarAddress,
    eventScheduleId,
    eventDungeonId,
    eventDungeonStageId,
    equipments,
    costumes,
    foods,
    runeInfos,
    playCount,
    id,
  }: EventDungeonBattleSweepArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.eventScheduleId = eventScheduleId;
    this.eventDungeonId = eventDungeonId;
    this.eventDungeonStageId = eventDungeonStageId;
    this.equipments = equipments;
    this.costumes = costumes;
    this.foods = foods;
    this.runeInfos = runeInfos;
    this.playCount = playCount;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      [
        "l",
        [
          this.avatarAddress.toBytes(),
          this.eventScheduleId.toString(),
          this.eventDungeonId.toString(),
          this.eventDungeonStageId.toString(),
          sortGuids(this.equipments),
          sortGuids(this.costumes),
          sortGuids(this.foods),
          sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize()),
          this.playCount.toString(),
        ],
      ],
    ]);
  }

  /**
   * lib9c reads `l` with at least 9 elements and ignores the rest; only
   * exactly 9 are accepted here. `playCount` must be 1..100 (lib9c throws
   * `PlayCountIsZeroException` / `ExceedPlayCountException` otherwise), so a
   * ticket count shown to the user is always one lib9c would use.
   * @throws ActionDecodeError
   */
  static decode(v: Value): EventDungeonBattleSweep {
    const w = "event_dungeon_battle_sweep";
    const { values, id } = expectGameActionRecord(v, ["l"], w);
    const l = expectList(values.get("l"), `${w}.l`, { length: 9 });
    return new EventDungeonBattleSweep({
      id,
      avatarAddress: expectAddress(l[0], `${w}.l[0](avatarAddress)`),
      eventScheduleId: BigInt(
        expectIntText(l[1], `${w}.l[1](eventScheduleId)`),
      ),
      eventDungeonId: BigInt(expectIntText(l[2], `${w}.l[2](eventDungeonId)`)),
      eventDungeonStageId: BigInt(
        expectIntText(l[3], `${w}.l[3](eventDungeonStageId)`),
      ),
      equipments: decodeGuidList(l[4], `${w}.l[4](equipments)`, {
        sorted: true,
      }),
      costumes: decodeGuidList(l[5], `${w}.l[5](costumes)`, { sorted: true }),
      foods: decodeGuidList(l[6], `${w}.l[6](foods)`, { sorted: true }),
      runeInfos: decodeRuneSlotInfos(l[7], `${w}.l[7](runeInfos)`),
      playCount: BigInt(
        expectIntText(l[8], `${w}.l[8](playCount)`, {
          min: 1,
          max: EVENT_DUNGEON_SWEEP_MAX_PLAY_COUNT,
        }),
      ),
    });
  }
}
