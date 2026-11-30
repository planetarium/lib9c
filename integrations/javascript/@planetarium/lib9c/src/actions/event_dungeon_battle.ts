import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectBoolean,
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

export type EventDungeonBattleArgs = {
  avatarAddress: Address;
  eventScheduleId: bigint;
  eventDungeonId: bigint;
  eventDungeonStageId: bigint;
  equipments: Array<Uint8Array>;
  costumes: Array<Uint8Array>;
  /** Consumed by the battle. */
  foods: Array<Uint8Array>;
  /** Buy a ticket with NCG when none is left. */
  buyTicketIfNeeded: boolean;
  runeInfos: Array<RuneSlotInfo>;
} & GameActionArgs;

const TYPE_ID = "event_dungeon_battle6";

/**
 * Plays an event dungeon stage once (lib9c `EventDungeonBattle`,
 * `event_dungeon_battle6`). All fields are in one positional list `l`.
 */
export class EventDungeonBattle extends GameAction {
  protected readonly type_id: string = TYPE_ID;

  public readonly avatarAddress: Address;
  public readonly eventScheduleId: bigint;
  public readonly eventDungeonId: bigint;
  public readonly eventDungeonStageId: bigint;
  public readonly equipments: Array<Uint8Array>;
  public readonly costumes: Array<Uint8Array>;
  public readonly foods: Array<Uint8Array>;
  public readonly buyTicketIfNeeded: boolean;
  public readonly runeInfos: Array<RuneSlotInfo>;

  constructor({
    avatarAddress,
    eventScheduleId,
    eventDungeonId,
    eventDungeonStageId,
    equipments,
    costumes,
    foods,
    buyTicketIfNeeded,
    runeInfos,
    id,
  }: EventDungeonBattleArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.eventScheduleId = eventScheduleId;
    this.eventDungeonId = eventDungeonId;
    this.eventDungeonStageId = eventDungeonStageId;
    this.equipments = equipments;
    this.costumes = costumes;
    this.foods = foods;
    this.buyTicketIfNeeded = buyTicketIfNeeded;
    this.runeInfos = runeInfos;
  }

  /**
   * Strictly decodes the `values` of an `event_dungeon_battle6` action
   * (lib9c `EventDungeonBattle.LoadPlainValueInternal`). `l` must have
   * exactly 9 elements; lib9c ignores any element after the 9th.
   * @throws ActionDecodeError
   */
  static decode(v: Value): EventDungeonBattle {
    const what = `${TYPE_ID}.values`;
    const { values: d, id } = expectGameActionRecord(v, ["l"], what);
    const l = expectList(d.get("l"), `${what}.l`, { length: 9 });
    const int = (i: number) => BigInt(expectIntText(l[i], `${what}.l[${i}]`));
    return new EventDungeonBattle({
      id,
      avatarAddress: expectAddress(l[0], `${what}.l[0]`),
      eventScheduleId: int(1),
      eventDungeonId: int(2),
      eventDungeonStageId: int(3),
      equipments: decodeGuidList(l[4], `${what}.l[4]`, { sorted: true }),
      costumes: decodeGuidList(l[5], `${what}.l[5]`, { sorted: true }),
      foods: decodeGuidList(l[6], `${what}.l[6]`, { sorted: true }),
      buyTicketIfNeeded: expectBoolean(l[7], `${what}.l[7]`),
      runeInfos: decodeRuneSlotInfos(l[8], `${what}.l[8]`),
    });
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
          this.buyTicketIfNeeded,
          sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize()),
        ],
      ],
    ]);
  }
}
