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
} from "../decoding.js";
import { decodeGuidList, sortGuids } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type InfiniteTowerBattleArgs = {
  avatarAddress: Address;
  infiniteTowerId: bigint;
  floorId: bigint;
  equipments: Array<Uint8Array>;
  costumes: Array<Uint8Array>;
  foods: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
  /** Buy one ticket when none is left (with NCG or the floor's item). */
  buyTicketIfNeeded: boolean;
  /** Pay the ticket with NCG instead of the floor's ticket item. */
  useNcgForTicket: boolean;
} & GameActionArgs;

/**
 * One infinite tower floor battle (`Lib9c/Action/InfiniteTowerBattle.cs`).
 * Uses one ticket.
 */
export class InfiniteTowerBattle extends GameAction {
  protected readonly type_id: string = "infinite_tower_battle";

  public readonly avatarAddress: Address;
  public readonly infiniteTowerId: bigint;
  public readonly floorId: bigint;
  public readonly equipments: Array<Uint8Array>;
  public readonly costumes: Array<Uint8Array>;
  public readonly foods: Array<Uint8Array>;
  public readonly runeInfos: Array<RuneSlotInfo>;
  public readonly buyTicketIfNeeded: boolean;
  public readonly useNcgForTicket: boolean;

  constructor({
    avatarAddress,
    infiniteTowerId,
    floorId,
    equipments,
    costumes,
    foods,
    runeInfos,
    buyTicketIfNeeded,
    useNcgForTicket,
    id,
  }: InfiniteTowerBattleArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.infiniteTowerId = infiniteTowerId;
    this.floorId = floorId;
    this.equipments = equipments;
    this.costumes = costumes;
    this.foods = foods;
    this.runeInfos = runeInfos;
    this.buyTicketIfNeeded = buyTicketIfNeeded;
    this.useNcgForTicket = useNcgForTicket;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["avatarAddress", this.avatarAddress.toBytes()],
      ["infiniteTowerId", this.infiniteTowerId.toString()],
      ["floorId", this.floorId.toString()],
      ["equipments", sortGuids(this.equipments)],
      ["costumes", sortGuids(this.costumes)],
      ["foods", sortGuids(this.foods)],
      ["r", sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize())],
      ["buyTicketIfNeeded", this.buyTicketIfNeeded],
      ["useNcgForTicket", this.useNcgForTicket],
    ]);
  }

  /** @throws ActionDecodeError */
  static decode(v: Value): InfiniteTowerBattle {
    const w = "infinite_tower_battle";
    const { values, id } = expectGameActionRecord(
      v,
      [
        "avatarAddress",
        "infiniteTowerId",
        "floorId",
        "equipments",
        "costumes",
        "foods",
        "r",
        "buyTicketIfNeeded",
        "useNcgForTicket",
      ],
      w,
    );
    return new InfiniteTowerBattle({
      id,
      avatarAddress: expectAddress(
        values.get("avatarAddress"),
        `${w}.avatarAddress`,
      ),
      infiniteTowerId: BigInt(
        expectIntText(values.get("infiniteTowerId"), `${w}.infiniteTowerId`),
      ),
      floorId: BigInt(expectIntText(values.get("floorId"), `${w}.floorId`)),
      equipments: decodeGuidList(values.get("equipments"), `${w}.equipments`, {
        sorted: true,
      }),
      costumes: decodeGuidList(values.get("costumes"), `${w}.costumes`, {
        sorted: true,
      }),
      foods: decodeGuidList(values.get("foods"), `${w}.foods`, {
        sorted: true,
      }),
      runeInfos: decodeRuneSlotInfos(values.get("r"), `${w}.r`),
      buyTicketIfNeeded: expectBoolean(
        values.get("buyTicketIfNeeded"),
        `${w}.buyTicketIfNeeded`,
      ),
      useNcgForTicket: expectBoolean(
        values.get("useNcgForTicket"),
        `${w}.useNcgForTicket`,
      ),
    });
  }
}
