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
} from "../decoding.js";
import { decodeGuidList } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type RaidArgs = {
  avatarAddress: Address;
  /** Serialized in the given order (lib9c does not sort raid item lists). */
  equipmentIds: Array<Uint8Array>;
  /** Serialized in the given order. */
  costumeIds: Array<Uint8Array>;
  /** Serialized in the given order. Consumed by the battle. */
  foodIds: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
  /** Buy a challenge ticket with NCG when none is left. */
  payNcg: boolean;
} & GameActionArgs;

const TYPE_ID = "raid7";
const KEYS = ["a", "e", "c", "f", "r", "p"] as const;

/**
 * Challenges the world boss (lib9c `Raid`, `raid7`).
 */
export class Raid extends GameAction {
  protected readonly type_id: string = TYPE_ID;

  public readonly avatarAddress: Address;
  public readonly equipmentIds: Array<Uint8Array>;
  public readonly costumeIds: Array<Uint8Array>;
  public readonly foodIds: Array<Uint8Array>;
  public readonly runeInfos: Array<RuneSlotInfo>;
  public readonly payNcg: boolean;

  constructor({
    avatarAddress,
    equipmentIds,
    costumeIds,
    foodIds,
    runeInfos,
    payNcg,
    id,
  }: RaidArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.equipmentIds = equipmentIds;
    this.costumeIds = costumeIds;
    this.foodIds = foodIds;
    this.runeInfos = runeInfos;
    this.payNcg = payNcg;
  }

  /**
   * Strictly decodes the `values` of a `raid7` action
   * (lib9c `Raid.LoadPlainValueInternal`). The item lists keep their order;
   * rune slots must be sorted by slot index, as lib9c writes them.
   * @throws ActionDecodeError
   */
  static decode(v: Value): Raid {
    const what = `${TYPE_ID}.values`;
    const { values: d, id } = expectGameActionRecord(v, KEYS, what);
    return new Raid({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      equipmentIds: decodeGuidList(d.get("e"), `${what}.e`, { sorted: false }),
      costumeIds: decodeGuidList(d.get("c"), `${what}.c`, { sorted: false }),
      foodIds: decodeGuidList(d.get("f"), `${what}.f`, { sorted: false }),
      runeInfos: decodeRuneSlotInfos(d.get("r"), `${what}.r`),
      payNcg: expectBoolean(d.get("p"), `${what}.p`),
    });
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["e", [...this.equipmentIds]],
      ["c", [...this.costumeIds]],
      ["f", [...this.foodIds]],
      ["r", sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize())],
      ["p", this.payNcg],
    ]);
  }
}
