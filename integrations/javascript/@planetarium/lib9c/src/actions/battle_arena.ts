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
import { decodeGuidList, sortGuids } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type BattleArenaArgs = {
  myAvatarAddress: Address;
  enemyAvatarAddress: Address;
  championshipId: bigint;
  round: bigint;
  /** Tickets to use; at least 1. A ticket is bought with NCG when none is left. */
  ticket: bigint;
  costumes: Array<Uint8Array>;
  equipments: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
} & GameActionArgs;

const TYPE_ID = "battle_arena15";
const KEYS = ["maa", "eaa", "chi", "rd", "tk", "cs", "es", "ri"] as const;

/**
 * Fights another avatar in the (on-chain) arena (lib9c `BattleArena`,
 * `battle_arena15`).
 */
export class BattleArena extends GameAction {
  protected readonly type_id: string = TYPE_ID;

  public readonly myAvatarAddress: Address;
  public readonly enemyAvatarAddress: Address;
  public readonly championshipId: bigint;
  public readonly round: bigint;
  public readonly ticket: bigint;
  public readonly costumes: Array<Uint8Array>;
  public readonly equipments: Array<Uint8Array>;
  public readonly runeInfos: Array<RuneSlotInfo>;

  constructor({
    myAvatarAddress,
    enemyAvatarAddress,
    championshipId,
    round,
    ticket,
    costumes,
    equipments,
    runeInfos,
    id,
  }: BattleArenaArgs) {
    super({ id });
    this.myAvatarAddress = myAvatarAddress;
    this.enemyAvatarAddress = enemyAvatarAddress;
    this.championshipId = championshipId;
    this.round = round;
    this.ticket = ticket;
    this.costumes = costumes;
    this.equipments = equipments;
    this.runeInfos = runeInfos;
  }

  /**
   * Strictly decodes the `values` of a `battle_arena15` action
   * (lib9c `BattleArena.LoadPlainValueInternal`).
   * @throws ActionDecodeError
   */
  static decode(v: Value): BattleArena {
    const what = `${TYPE_ID}.values`;
    const { values: d, id } = expectGameActionRecord(v, KEYS, what);
    const int = (key: string, min?: number) =>
      BigInt(expectIntText(d.get(key), `${what}.${key}`, { min }));
    return new BattleArena({
      id,
      myAvatarAddress: expectAddress(d.get("maa"), `${what}.maa`),
      enemyAvatarAddress: expectAddress(d.get("eaa"), `${what}.eaa`),
      championshipId: int("chi"),
      round: int("rd"),
      // lib9c refuses a ticket count below 1 while reading (ValidateTicket).
      ticket: int("tk", 1),
      costumes: decodeGuidList(d.get("cs"), `${what}.cs`, { sorted: true }),
      equipments: decodeGuidList(d.get("es"), `${what}.es`, { sorted: true }),
      runeInfos: decodeRuneSlotInfos(d.get("ri"), `${what}.ri`),
    });
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["maa", this.myAvatarAddress.toBytes()],
      ["eaa", this.enemyAvatarAddress.toBytes()],
      ["chi", this.championshipId.toString()],
      ["rd", this.round.toString()],
      ["tk", this.ticket.toString()],
      ["cs", sortGuids(this.costumes)],
      ["es", sortGuids(this.equipments)],
      ["ri", sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize())],
    ]);
  }
}
