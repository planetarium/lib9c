import { Buffer } from "buffer";
import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectBoolean,
  expectDistinct,
  expectGameActionRecord,
  expectGuid,
  expectInt32Integer,
  expectList,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * A stackable collection material (lib9c `FungibleCollectionMaterial`),
 * burned by count. Serialized as `[0, itemId, itemCount]` (Integers).
 */
export type FungibleCollectionMaterial = {
  type: "fungible";
  /** An item sheet id (a material or a consumable). */
  itemId: number;
  itemCount: number;
};

/**
 * A single equipment or costume used as a collection material (lib9c
 * `NonFungibleCollectionMaterial`), burned by its id. Serialized as
 * `[1, itemId, itemCount, nonFungibleId, level, skillContains]`.
 */
export type NonFungibleCollectionMaterial = {
  type: "nonFungible";
  /** The item sheet id of the equipment or costume. */
  itemId: number;
  /** Must match the `CollectionSheet` count; one item is burned. */
  itemCount: number;
  /** The item's 16-byte Guid (`Guid.ToByteArray()` order). */
  nonFungibleId: Uint8Array;
  level: number;
  skillContains: boolean;
};

export type CollectionMaterial =
  | FungibleCollectionMaterial
  | NonFungibleCollectionMaterial;

export type CollectionData = {
  /** A `CollectionSheet` id. */
  collectionId: number;
  /** Every material is burned. */
  materials: readonly CollectionMaterial[];
};

/**
 * The arguments of the `ActivateCollection` action.
 */
export type ActivateCollectionArgs = {
  avatarAddress: Address;
  collectionData: readonly CollectionData[];
} & GameActionArgs;

/** lib9c `ActivateCollection.MaxCollectionDataCount`. */
export const MAX_COLLECTION_DATA_COUNT = 10;

const FUNGIBLE = 0n;
const NON_FUNGIBLE = 1n;

function encodeMaterial(m: CollectionMaterial): Value {
  return m.type === "fungible"
    ? [FUNGIBLE, BigInt(m.itemId), BigInt(m.itemCount)]
    : [
        NON_FUNGIBLE,
        BigInt(m.itemId),
        BigInt(m.itemCount),
        m.nonFungibleId,
        BigInt(m.level),
        m.skillContains,
      ];
}

function decodeMaterial(v: Value, what: string): CollectionMaterial {
  const l = expectList(v, what);
  const type = l.length > 0 ? l[0] : undefined;
  if (type === FUNGIBLE) {
    expectList(v, what, { length: 3 });
    return {
      type: "fungible",
      itemId: expectInt32Integer(l[1], `${what}.itemId`),
      itemCount: expectInt32Integer(l[2], `${what}.itemCount`, { min: 1 }),
    };
  }
  if (type === NON_FUNGIBLE) {
    expectList(v, what, { length: 6 });
    return {
      type: "nonFungible",
      itemId: expectInt32Integer(l[1], `${what}.itemId`),
      itemCount: expectInt32Integer(l[2], `${what}.itemCount`, { min: 1 }),
      nonFungibleId: expectGuid(l[3], `${what}.nonFungibleId`),
      level: expectInt32Integer(l[4], `${what}.level`),
      skillContains: expectBoolean(l[5], `${what}.skillContains`),
    };
  }
  fail(`${what}: unknown material type`);
}

/**
 * The `ActivateCollection` action (`activate_collection`). Burns the given
 * materials to activate collections. `values` is
 * `{"id": Guid, "a": avatarAddress, "c": [[collectionId, [material...]]...]}`
 * where the numbers are Integers.
 */
export class ActivateCollection extends GameAction {
  protected readonly type_id: string = "activate_collection";

  public readonly avatarAddress: Address;
  public readonly collectionData: readonly CollectionData[];

  constructor({ avatarAddress, collectionData, id }: ActivateCollectionArgs) {
    super({ id });

    this.avatarAddress = avatarAddress;
    this.collectionData = collectionData.map((c) => ({
      collectionId: c.collectionId,
      materials: c.materials.map((m) => ({ ...m })),
    }));
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      [
        "c",
        this.collectionData.map((c) => [
          BigInt(c.collectionId),
          c.materials.map(encodeMaterial),
        ]),
      ],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `activate_collection` action. lib9c
   * refuses (in `Execute`) more than 10 collections, a repeated collection
   * id and a non-fungible item burned twice; so does this decoder. Counts
   * must be at least 1 and a material's type must be exactly 0 or 1.
   * @throws ActionDecodeError
   */
  static decode(values: Value): ActivateCollection {
    const what = "activate_collection.values";
    const { values: d, id } = expectGameActionRecord(values, ["a", "c"], what);
    const collectionData = expectList(d.get("c"), `${what}.c`, {
      max: MAX_COLLECTION_DATA_COUNT,
    }).map((v, i): CollectionData => {
      const w = `${what}.c[${i}]`;
      const l = expectList(v, w, { length: 2 });
      return {
        collectionId: expectInt32Integer(l[0], `${w}.collectionId`),
        materials: expectList(l[1], `${w}.materials`).map((m, j) =>
          decodeMaterial(m, `${w}.materials[${j}]`),
        ),
      };
    });
    expectDistinct(collectionData, (c) => c.collectionId, `${what}.c`);
    expectDistinct(
      collectionData.flatMap((c) =>
        c.materials.flatMap((m) => (m.type === "nonFungible" ? [m] : [])),
      ),
      (m) => Buffer.from(m.nonFungibleId).toString("hex"),
      `${what}.c nonFungibleId`,
    );
    return new ActivateCollection({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      collectionData,
    });
  }
}
