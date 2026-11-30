import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectBoolean,
  expectEnumName,
  expectGameActionRecord,
  expectText,
} from "../decoding.js";
import { decodeGuidList, sortGuids } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

/** `Nekoyume.Action.Arena.ArenaProvider`, serialized by name. */
export const ARENA_PROVIDERS = ["PLANETARIUM"] as const;
export type ArenaProvider = (typeof ARENA_PROVIDERS)[number];

export type BattleArgs = {
  myAvatarAddress: Address;
  enemyAvatarAddress: Address;
  /** The battle token issued by the arena service. lib9c does not check it. */
  memo: string;
  arenaProvider: ArenaProvider;
  /** Use one AP potion when the avatar has less than 5 AP. */
  chargeAp: boolean;
  costumes: Array<Uint8Array>;
  equipments: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
} & GameActionArgs;

/**
 * The arena battle (`Lib9c/Action/Arena/Battle.cs`). Costs 5 AP.
 */
export class Battle extends GameAction {
  protected readonly type_id: string = "battle";

  public readonly myAvatarAddress: Address;
  public readonly enemyAvatarAddress: Address;
  public readonly memo: string;
  public readonly arenaProvider: ArenaProvider;
  public readonly chargeAp: boolean;
  public readonly costumes: Array<Uint8Array>;
  public readonly equipments: Array<Uint8Array>;
  public readonly runeInfos: Array<RuneSlotInfo>;

  constructor({
    myAvatarAddress,
    enemyAvatarAddress,
    memo,
    arenaProvider,
    chargeAp,
    costumes,
    equipments,
    runeInfos,
    id,
  }: BattleArgs) {
    super({ id });
    this.myAvatarAddress = myAvatarAddress;
    this.enemyAvatarAddress = enemyAvatarAddress;
    this.memo = memo;
    this.arenaProvider = arenaProvider;
    this.chargeAp = chargeAp;
    this.costumes = costumes;
    this.equipments = equipments;
    this.runeInfos = runeInfos;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["maa", this.myAvatarAddress.toBytes()],
      ["eaa", this.enemyAvatarAddress.toBytes()],
      ["m", this.memo],
      ["arp", this.arenaProvider],
      ["cha", this.chargeAp],
      ["cs", sortGuids(this.costumes)],
      ["es", sortGuids(this.equipments)],
      ["ri", sortRuneSlotInfos(this.runeInfos).map((r) => r.serialize())],
    ]);
  }

  /** @throws ActionDecodeError */
  static decode(v: Value): Battle {
    const { values, id } = expectGameActionRecord(
      v,
      ["maa", "eaa", "m", "arp", "cha", "cs", "es", "ri"],
      "battle",
    );
    return new Battle({
      id,
      myAvatarAddress: expectAddress(values.get("maa"), "battle.maa"),
      enemyAvatarAddress: expectAddress(values.get("eaa"), "battle.eaa"),
      memo: expectText(values.get("m"), "battle.m"),
      arenaProvider: expectEnumName(
        values.get("arp"),
        ARENA_PROVIDERS,
        "battle.arp",
      ),
      chargeAp: expectBoolean(values.get("cha"), "battle.cha"),
      costumes: decodeGuidList(values.get("cs"), "battle.cs", { sorted: true }),
      equipments: decodeGuidList(values.get("es"), "battle.es", {
        sorted: true,
      }),
      runeInfos: decodeRuneSlotInfos(values.get("ri"), "battle.ri"),
    });
  }
}
