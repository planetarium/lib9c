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
import { decodeEntryCost, keysWithEntryCost } from "./hack_and_slash.js";

export type HackAndSlashSweepArgs = {
  avatarAddress: Address;
  worldId: bigint;
  stageId: bigint;
  costumes: Array<Uint8Array>;
  equipments: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
  /** Action point potions to use (lib9c allows 0 to 100). */
  apStoneCount: bigint;
  /** Action points to spend, all of it (a remainder below the stage cost is lost too). */
  actionPoint: bigint;
  /**
   * The entry cost material item id of the stage (`StageSheet`), or 0 (the
   * default) for a stage without one. Not serialized when 0.
   */
  entryCostItemId?: bigint;
  /**
   * The total entry cost material count (sheet count × play count), or 0
   * (the default). Not serialized when 0.
   */
  entryCostItemCount?: bigint;
} & GameActionArgs;

const TYPE_ID = "hack_and_slash_sweep10";
const KEYS = [
  "avatarAddress",
  "worldId",
  "stageId",
  "costumes",
  "equipments",
  "runeInfos",
  "apStoneCount",
  "actionPoint",
] as const;

/**
 * Sweeps (auto-clears) an already playable stage, spending action points and
 * action point potions (lib9c `HackAndSlashSweep`, `hack_and_slash_sweep10`).
 */
export class HackAndSlashSweep extends GameAction {
  protected readonly type_id: string = TYPE_ID;

  public readonly avatarAddress: Address;
  public readonly worldId: bigint;
  public readonly stageId: bigint;
  public readonly costumes: Array<Uint8Array>;
  public readonly equipments: Array<Uint8Array>;
  public readonly runeInfos: Array<RuneSlotInfo>;
  public readonly apStoneCount: bigint;
  public readonly actionPoint: bigint;
  public readonly entryCostItemId: bigint;
  public readonly entryCostItemCount: bigint;

  constructor({
    avatarAddress,
    worldId,
    stageId,
    costumes,
    equipments,
    runeInfos,
    apStoneCount,
    actionPoint,
    entryCostItemId,
    entryCostItemCount,
    id,
  }: HackAndSlashSweepArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.worldId = worldId;
    this.stageId = stageId;
    this.costumes = costumes;
    this.equipments = equipments;
    this.runeInfos = runeInfos;
    this.apStoneCount = apStoneCount;
    this.actionPoint = actionPoint;
    this.entryCostItemId = entryCostItemId ?? 0n;
    this.entryCostItemCount = entryCostItemCount ?? 0n;
  }

  /**
   * Strictly decodes the `values` of a `hack_and_slash_sweep10` action
   * (lib9c `HackAndSlashSweep.LoadPlainValueInternal`).
   * @throws ActionDecodeError
   */
  static decode(v: Value): HackAndSlashSweep {
    const what = `${TYPE_ID}.values`;
    const { values: d, id } = expectGameActionRecord(
      v,
      keysWithEntryCost(v, KEYS, what),
      what,
    );
    const int = (key: string, min?: number) =>
      BigInt(expectIntText(d.get(key), `${what}.${key}`, { min }));
    return new HackAndSlashSweep({
      id,
      avatarAddress: expectAddress(
        d.get("avatarAddress"),
        `${what}.avatarAddress`,
      ),
      worldId: int("worldId"),
      stageId: int("stageId"),
      costumes: decodeGuidList(d.get("costumes"), `${what}.costumes`, {
        sorted: true,
      }),
      equipments: decodeGuidList(d.get("equipments"), `${what}.equipments`, {
        sorted: true,
      }),
      runeInfos: decodeRuneSlotInfos(d.get("runeInfos"), `${what}.runeInfos`),
      apStoneCount: int("apStoneCount", 0),
      actionPoint: int("actionPoint", 0),
      ...decodeEntryCost(d, what),
    });
  }

  protected plain_value_internal(): Dictionary {
    const params: [string, Value][] = [
      ["costumes", sortGuids(this.costumes)],
      ["equipments", sortGuids(this.equipments)],
      [
        "runeInfos",
        sortRuneSlotInfos(this.runeInfos).map((rune) => rune.serialize()),
      ],
      ["avatarAddress", this.avatarAddress.toBytes()],
      ["apStoneCount", this.apStoneCount.toString()],
      ["actionPoint", this.actionPoint.toString()],
      ["worldId", this.worldId.toString()],
      ["stageId", this.stageId.toString()],
    ];
    if (this.entryCostItemId !== 0n) {
      params.push(["entryCostItemId", this.entryCostItemId]);
    }
    if (this.entryCostItemCount !== 0n) {
      params.push(["entryCostItemCount", this.entryCostItemCount]);
    }
    return new BencodexDictionary(params);
  }
}
