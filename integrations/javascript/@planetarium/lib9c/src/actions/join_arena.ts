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

export type JoinArenaArgs = {
  avatarAddress: Address;
  championshipId: bigint;
  round: bigint;
  costumes: Array<Uint8Array>;
  equipments: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
} & GameActionArgs;

const TYPE_ID = "join_arena4";
const KEYS = [
  "avatarAddress",
  "championshipId",
  "round",
  "costumes",
  "equipments",
  "runeInfos",
] as const;

export class JoinArena extends GameAction {
  protected readonly type_id: string = TYPE_ID;

  public readonly avatarAddress: Address;
  public readonly championshipId: bigint;
  public readonly round: bigint;
  public readonly costumes: Array<Uint8Array>;
  public readonly equipments: Array<Uint8Array>;
  public readonly runeInfos: Array<RuneSlotInfo>;

  constructor({
    avatarAddress,
    championshipId,
    round,
    costumes,
    equipments,
    runeInfos,
    id,
  }: JoinArenaArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.championshipId = championshipId;
    this.round = round;
    this.costumes = costumes;
    this.equipments = equipments;
    this.runeInfos = runeInfos;
  }

  /**
   * Strictly decodes the `values` of a `join_arena4` action
   * (lib9c `JoinArena.LoadPlainValueInternal`).
   * @throws ActionDecodeError
   */
  static decode(v: Value): JoinArena {
    const what = `${TYPE_ID}.values`;
    const { values: d, id } = expectGameActionRecord(v, KEYS, what);
    const int = (key: string) =>
      BigInt(expectIntText(d.get(key), `${what}.${key}`));
    return new JoinArena({
      id,
      avatarAddress: expectAddress(
        d.get("avatarAddress"),
        `${what}.avatarAddress`,
      ),
      championshipId: int("championshipId"),
      round: int("round"),
      costumes: decodeGuidList(d.get("costumes"), `${what}.costumes`, {
        sorted: true,
      }),
      equipments: decodeGuidList(d.get("equipments"), `${what}.equipments`, {
        sorted: true,
      }),
      runeInfos: decodeRuneSlotInfos(d.get("runeInfos"), `${what}.runeInfos`),
    });
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["avatarAddress", this.avatarAddress.toBytes()],
      ["championshipId", this.championshipId.toString()],
      ["round", this.round.toString()],
      ["costumes", sortGuids(this.costumes)],
      ["equipments", sortGuids(this.equipments)],
      [
        "runeInfos",
        sortRuneSlotInfos(this.runeInfos).map((rune) => rune.serialize()),
      ],
    ]);
  }
}
