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
  expectIntText,
  expectInteger,
  fail,
} from "../decoding.js";
import { decodeGuidList, sortGuids } from "../models/guid_list.js";
import {
  type RuneSlotInfo,
  decodeRuneSlotInfos,
  sortRuneSlotInfos,
} from "../models/rune_slot_info.js";
import { GameAction, type GameActionArgs } from "./common.js";

const INT32_MAX = 2147483647n;

/**
 * The optional `entryCostItemId` / `entryCostItemCount` pair of
 * `hack_and_slash22` and `hack_and_slash_sweep10` (Bencodex Integer, not
 * text). lib9c writes each only when it is non-zero, and an execution only
 * succeeds when both match the stage sheet, so the decoder accepts both or
 * neither, each a positive int32.
 */
export function decodeEntryCost(
  d: Dictionary,
  what: string,
): { entryCostItemId: bigint; entryCostItemCount: bigint } {
  if (!d.has("entryCostItemId") && !d.has("entryCostItemCount")) {
    return { entryCostItemId: 0n, entryCostItemCount: 0n };
  }
  const positiveInt32 = (key: string) => {
    const n = expectInteger(d.get(key), `${what}.${key}`);
    if (n < 1n || n > INT32_MAX) fail(`${what}.${key}: out of range`);
    return n;
  };
  return {
    entryCostItemId: positiveInt32("entryCostItemId"),
    entryCostItemCount: positiveInt32("entryCostItemCount"),
  };
}

/** The keys of a `values` dictionary, plus the entry cost pair if present. */
export function keysWithEntryCost(
  v: Value | undefined,
  keys: readonly string[],
  what: string,
): string[] {
  const d = expectDictionary(v, what);
  return d.has("entryCostItemId") || d.has("entryCostItemCount")
    ? [...keys, "entryCostItemId", "entryCostItemCount"]
    : [...keys];
}

export type HackAndSlashArgs = {
  costumes: Array<Uint8Array>;
  equipments: Array<Uint8Array>;
  foods: Array<Uint8Array>;
  runeInfos: Array<RuneSlotInfo>;
  worldId: bigint;
  stageId: bigint;
  stageBuffId: bigint | null;
  avatarAddress: Address;
  totalPlayCount: bigint;
  apStoneCount: bigint;
  /**
   * The entry cost material item id of the stage (`StageSheet`), or 0 (the
   * default) for a stage without one. Not serialized when 0.
   */
  entryCostItemId?: bigint;
  /**
   * The total entry cost material count (sheet count × `totalPlayCount`), or
   * 0 (the default). Not serialized when 0.
   */
  entryCostItemCount?: bigint;
} & GameActionArgs;

const TYPE_ID = "hack_and_slash22";
const KEYS = [
  "avatarAddress",
  "worldId",
  "stageId",
  "equipments",
  "costumes",
  "foods",
  "r",
  "totalPlayCount",
  "apStoneCount",
] as const;

export class HackAndSlash extends GameAction {
  protected readonly type_id: string = TYPE_ID;

  public readonly avatarAddress: Address;
  public readonly worldId: bigint;
  public readonly stageId: bigint;
  public readonly costumes: Array<Uint8Array>;
  public readonly equipments: Array<Uint8Array>;
  public readonly foods: Array<Uint8Array>;
  public readonly totalPlayCount: bigint;
  public readonly apStoneCount: bigint;
  public readonly runeInfos: Array<RuneSlotInfo>;
  public readonly stageBuffId: bigint | null;
  public readonly entryCostItemId: bigint;
  public readonly entryCostItemCount: bigint;

  constructor({
    avatarAddress,
    worldId,
    stageId,
    equipments,
    foods,
    totalPlayCount,
    apStoneCount,
    runeInfos,
    stageBuffId,
    costumes,
    entryCostItemId,
    entryCostItemCount,
    id,
  }: HackAndSlashArgs) {
    super({ id });
    this.costumes = costumes;
    this.avatarAddress = avatarAddress;
    this.worldId = worldId;
    this.stageId = stageId;
    this.equipments = equipments;
    this.foods = foods;
    this.totalPlayCount = totalPlayCount;
    this.apStoneCount = apStoneCount;
    this.runeInfos = runeInfos;
    this.stageBuffId = stageBuffId;
    this.entryCostItemId = entryCostItemId ?? 0n;
    this.entryCostItemCount = entryCostItemCount ?? 0n;
  }

  /**
   * Strictly decodes the `values` of a `hack_and_slash22` action
   * (lib9c `HackAndSlash.LoadPlainValueInternal`).
   * @throws ActionDecodeError
   */
  static decode(v: Value): HackAndSlash {
    const what = `${TYPE_ID}.values`;
    const keys = keysWithEntryCost(v, KEYS, what);
    if (expectDictionary(v, what).has("stageBuffId")) keys.push("stageBuffId");
    const { values: d, id } = expectGameActionRecord(v, keys, what);
    const int = (key: string, min?: number) =>
      BigInt(expectIntText(d.get(key), `${what}.${key}`, { min }));
    return new HackAndSlash({
      id,
      avatarAddress: expectAddress(
        d.get("avatarAddress"),
        `${what}.avatarAddress`,
      ),
      worldId: int("worldId"),
      stageId: int("stageId"),
      equipments: decodeGuidList(d.get("equipments"), `${what}.equipments`, {
        sorted: true,
      }),
      costumes: decodeGuidList(d.get("costumes"), `${what}.costumes`, {
        sorted: true,
      }),
      foods: decodeGuidList(d.get("foods"), `${what}.foods`, { sorted: true }),
      runeInfos: decodeRuneSlotInfos(d.get("r"), `${what}.r`),
      totalPlayCount: int("totalPlayCount", 1),
      apStoneCount: int("apStoneCount", 0),
      // lib9c also reads `null` here (`ToNullableInteger`), but never writes
      // it: no buff is written as no key.
      stageBuffId: d.has("stageBuffId") ? int("stageBuffId") : null,
      ...decodeEntryCost(d, what),
    });
  }

  protected plain_value_internal(): Dictionary {
    const params: [string, Value][] = [
      ["avatarAddress", this.avatarAddress.toBytes()],
      ["equipments", sortGuids(this.equipments)],
      ["costumes", sortGuids(this.costumes)],
      ["foods", sortGuids(this.foods)],
      ["r", sortRuneSlotInfos(this.runeInfos).map((rune) => rune.serialize())],
      ["worldId", this.worldId.toString()],
      ["stageId", this.stageId.toString()],
      ["totalPlayCount", this.totalPlayCount.toString()],
      ["apStoneCount", this.apStoneCount.toString()],
    ];

    if (this.entryCostItemId !== 0n) {
      params.push(["entryCostItemId", this.entryCostItemId]);
    }
    if (this.entryCostItemCount !== 0n) {
      params.push(["entryCostItemCount", this.entryCostItemCount]);
    }
    if (this.stageBuffId !== null) {
      params.push(["stageBuffId", this.stageBuffId.toString()]);
    }

    return new BencodexDictionary(params);
  }
}
