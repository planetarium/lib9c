import { Buffer } from "buffer";
import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Key,
  type Value,
  isDictionary,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectGuid,
  expectIntText,
  expectInteger,
  expectList,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `ItemEnhancement` action.
 */
export type ItemEnhancementArgs = {
  /** The avatar that owns the equipment. */
  avatarAddress: Address;
  /** The equipment to enhance (a .NET Guid, `Guid.ToByteArray()` order). */
  itemId: Uint8Array;
  /** The equipments consumed as materials. lib9c sorts them by Guid. */
  materialIds: Uint8Array[];
  /**
   * The combination slot. lib9c always writes it; when omitted here the key
   * is left out and lib9c reads it as 0.
   */
  slotIndex?: number | null;
  /**
   * Hammers as `[hammerId, count]` pairs, each id once. lib9c writes them
   * sorted by id and leaves the key out when there are none.
   */
  hammers?: [number, number][];
} & GameActionArgs;

const INT32_MAX = 2147483647n;

/**
 * The `ItemEnhancement` action enhances an equipment, consuming other
 * equipments and hammers as materials.
 */
export class ItemEnhancement extends GameAction {
  protected readonly type_id: string = "item_enhancement14";

  public readonly avatarAddress: Address;
  public readonly itemId: Uint8Array;
  public readonly materialIds: Uint8Array[];
  public readonly slotIndex: number | null;
  public readonly hammers: [number, number][];

  constructor({
    avatarAddress,
    itemId,
    materialIds,
    slotIndex,
    hammers,
    id,
  }: ItemEnhancementArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.itemId = itemId;
    this.materialIds = materialIds;
    this.slotIndex = slotIndex ?? null;
    this.hammers = hammers ?? [];
  }

  protected plain_value_internal(): Dictionary {
    const params: [Key, Value][] = [
      ["itemId", this.itemId],
      ["materialIds", this.materialIds.map((m) => m)],
      ["avatarAddress", this.avatarAddress.toBytes()],
    ];
    if (this.slotIndex !== null) {
      params.push(["slotIndex", this.slotIndex.toString()]);
    }
    if (this.hammers.length > 0) {
      params.push([
        "hammers",
        this.hammers.map(([hammerId, count]) => [
          BigInt(hammerId),
          BigInt(count),
        ]),
      ]);
    }
    return new BencodexDictionary(params);
  }

  /**
   * Strictly decode the `values` of an `item_enhancement14` action
   * (`ItemEnhancement.LoadPlainValueInternal`).
   *
   * `slotIndex` (text) and `hammers` (a list of `[Integer id, Integer count]`)
   * are optional. Stricter than lib9c:
   * - a repeated material id is refused (lib9c silently uses it once, so the
   *   number of destroyed equipments would be shown wrong);
   * - a hammer count below 1 is refused;
   * - `hammers`, when present, must not be empty (lib9c never writes an
   *   empty list).
   * A repeated hammer id is refused as lib9c does (`Dictionary.Add` throws).
   * @throws ActionDecodeError
   */
  static decode(values: Value): ItemEnhancement {
    const what = "item_enhancement14";
    const required = ["itemId", "materialIds", "avatarAddress"];
    const optional = ["slotIndex", "hammers"].filter(
      (k) => isDictionary(values) && values.has(k),
    );
    const { values: d, id } = expectGameActionRecord(
      values,
      [...required, ...optional],
      what,
    );

    const seen = new Set<string>();
    const materialIds = expectList(
      d.get("materialIds"),
      `${what}.materialIds`,
    ).map((v, i) => {
      const guid = expectGuid(v, `${what}.materialIds[${i}]`);
      const hex = Buffer.from(guid).toString("hex");
      if (seen.has(hex)) fail(`${what}.materialIds[${i}]: duplicate id`);
      seen.add(hex);
      return guid;
    });

    const slotIndex = d.has("slotIndex")
      ? expectIntText(d.get("slotIndex"), `${what}.slotIndex`)
      : null;

    let hammers: [number, number][] = [];
    if (d.has("hammers")) {
      const hammerIds = new Set<number>();
      hammers = expectList(d.get("hammers"), `${what}.hammers`, {
        min: 1,
      }).map((v, i) => {
        const at = `${what}.hammers[${i}]`;
        const pair = expectList(v, at, { length: 2 });
        const hammerId = expectInteger(pair[0], `${at}[0]`);
        const count = expectInteger(pair[1], `${at}[1]`);
        if (hammerId < -INT32_MAX - 1n || hammerId > INT32_MAX) {
          fail(`${at}[0]: out of range`);
        }
        if (count < 1n || count > INT32_MAX) fail(`${at}[1]: out of range`);
        if (hammerIds.has(Number(hammerId))) {
          fail(`${at}[0]: duplicate hammer id`);
        }
        hammerIds.add(Number(hammerId));
        return [Number(hammerId), Number(count)];
      });
    }

    return new ItemEnhancement({
      id,
      avatarAddress: expectAddress(
        d.get("avatarAddress"),
        `${what}.avatarAddress`,
      ),
      itemId: expectGuid(d.get("itemId"), `${what}.itemId`),
      materialIds,
      slotIndex,
      hammers,
    });
  }
}
