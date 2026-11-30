import type { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectBoolean,
  expectEnumName,
  expectGuid,
  expectIntText,
  expectList,
  fail,
} from "../decoding.js";
import { ITEM_SUB_TYPES, type ItemSubType } from "./item_sub_type.js";

/**
 * Names of lib9c `Nekoyume.Model.Market.ProductType`
 * (`Lib9c/Model/Market/ProductType.cs`), serialized by name.
 */
export const PRODUCT_TYPES = [
  "Fungible",
  "FungibleAssetValue",
  "NonFungible",
] as const;

export type ProductType = (typeof PRODUCT_TYPES)[number];

/** The product types of an item (everything but `FungibleAssetValue`). */
export type ItemProductType = Exclude<ProductType, "FungibleAssetValue">;

const ITEM_PRODUCT_TYPES: readonly ItemProductType[] = [
  "Fungible",
  "NonFungible",
];

function checkGuid(id: Uint8Array, what: string): void {
  if (id.length !== 16) throw new RangeError(`'${what}' must be 16-length.`);
}

/**
 * A market price. lib9c compares it with the chain's gold currency (NCG, a
 * legacy currency with 2 decimal places), so anything else can never be paid;
 * it is refused here so that no other currency is ever shown as a price. The
 * minters differ by network and are not checked.
 */
function decodePrice(v: Value | undefined, what: string): FungibleAssetValue {
  const price = decodeFungibleAssetValue(v, what);
  const c = price.currency;
  if (
    c.ticker !== "NCG" ||
    c.decimalPlaces !== 2 ||
    c.totalSupplyTrackable ||
    c.maximumSupply !== null
  ) {
    fail(`${what}: the price must be in NCG`);
  }
  if (price.rawValue <= 0n) fail(`${what}: the price must be positive`);
  return price;
}

/**
 * The price of a new registration: lib9c `ValidatePrice` requires a whole
 * number of NCG, at least 1 (`RegisterInfo.cs`, `AssetInfo.cs`).
 */
function decodeRegisterPrice(
  v: Value | undefined,
  what: string,
): FungibleAssetValue {
  const price = decodePrice(v, what);
  if (price.rawValue < 100n || price.rawValue % 100n !== 0n) {
    fail(`${what}: the price must be a whole number of NCG, at least 1`);
  }
  return price;
}

/** The arguments of `RegisterInfo`. */
export type RegisterInfoArgs = {
  /** The seller's avatar. It must be the action's avatar. */
  avatarAddress: Address;
  /** The price in NCG. */
  price: FungibleAssetValue;
  /** `Fungible` for materials, `NonFungible` for everything else. */
  type: ItemProductType;
  /** The item's tradable id (.NET Guid bytes). */
  tradableId: Uint8Array;
  /** How many to register. Always 1 for `NonFungible`. */
  itemCount: number;
};

/**
 * Registers an item on the market (lib9c `Nekoyume.Action.RegisterInfo`).
 * Serialized as `[avatar, price, type, tradableId, itemCount]`.
 */
export class RegisterInfo {
  public readonly avatarAddress: Address;
  public readonly price: FungibleAssetValue;
  public readonly type: ItemProductType;
  public readonly tradableId: Uint8Array;
  public readonly itemCount: number;

  constructor({
    avatarAddress,
    price,
    type,
    tradableId,
    itemCount,
  }: RegisterInfoArgs) {
    checkGuid(tradableId, "tradableId");
    this.avatarAddress = avatarAddress;
    this.price = price;
    this.type = type;
    this.tradableId = tradableId;
    this.itemCount = itemCount;
  }

  serialize(): Value {
    return [
      this.avatarAddress.toBytes(),
      encodeFungibleAssetValue(this.price),
      this.type,
      this.tradableId,
      this.itemCount.toString(),
    ];
  }

  /**
   * Strict decoder. Besides the shape, it refuses what lib9c `Validate` /
   * `ValidatePrice` refuse before reading any state: a count below 1, a
   * `NonFungible` count other than 1, and a price that is not a whole number
   * of NCG (at least 1).
   * @throws ActionDecodeError
   */
  static decode(v: Value | undefined, what = "registerInfo"): RegisterInfo {
    const l = expectList(v, what, { length: 5 });
    const type = expectEnumName(l[2], ITEM_PRODUCT_TYPES, `${what}.type`);
    const itemCount = expectIntText(l[4], `${what}.itemCount`, { min: 1 });
    if (type === "NonFungible" && itemCount !== 1) {
      fail(`${what}.itemCount: must be 1 for a NonFungible item`);
    }
    return new RegisterInfo({
      avatarAddress: expectAddress(l[0], `${what}.avatarAddress`),
      price: decodeRegisterPrice(l[1], `${what}.price`),
      type,
      tradableId: expectGuid(l[3], `${what}.tradableId`),
      itemCount,
    });
  }
}

/** The arguments of `AssetInfo`. */
export type AssetInfoArgs = {
  /** The seller's avatar, which the asset leaves. It must be the action's avatar. */
  avatarAddress: Address;
  /** The price in NCG. */
  price: FungibleAssetValue;
  /** The fungible asset to sell. */
  asset: FungibleAssetValue;
};

/**
 * Registers a fungible asset on the market (lib9c `Nekoyume.Action.AssetInfo`).
 * Serialized as `[avatar, price, "FungibleAssetValue", asset]`.
 */
export class AssetInfo {
  public readonly avatarAddress: Address;
  public readonly price: FungibleAssetValue;
  public readonly type = "FungibleAssetValue" as const;
  public readonly asset: FungibleAssetValue;

  constructor({ avatarAddress, price, asset }: AssetInfoArgs) {
    this.avatarAddress = avatarAddress;
    this.price = price;
    this.asset = asset;
  }

  serialize(): Value {
    return [
      this.avatarAddress.toBytes(),
      encodeFungibleAssetValue(this.price),
      this.type,
      encodeFungibleAssetValue(this.asset),
    ];
  }

  /**
   * Strict decoder. Besides the shape, it refuses what lib9c `Validate` /
   * `ValidatePrice` refuse before reading any state: an asset below one unit
   * of its currency and a price that is not a whole number of NCG.
   * @throws ActionDecodeError
   */
  static decode(v: Value | undefined, what = "assetInfo"): AssetInfo {
    const l = expectList(v, what, { length: 4 });
    expectEnumName(l[2], ["FungibleAssetValue"] as const, `${what}.type`);
    const asset = decodeFungibleAssetValue(l[3], `${what}.asset`);
    if (asset.rawValue < 10n ** BigInt(asset.currency.decimalPlaces)) {
      fail(`${what}.asset: must be at least one unit`);
    }
    return new AssetInfo({
      avatarAddress: expectAddress(l[0], `${what}.avatarAddress`),
      price: decodeRegisterPrice(l[1], `${what}.price`),
      asset,
    });
  }
}

/** lib9c `IRegisterInfo`. */
export type IRegisterInfo = RegisterInfo | AssetInfo;

/**
 * lib9c `ProductFactory.DeserializeRegisterInfo`: `[2]` decides the class
 * (`FungibleAssetValue` → `AssetInfo`, 4 elements; otherwise `RegisterInfo`,
 * 5 elements). lib9c does not check the length; this does.
 * @throws ActionDecodeError
 */
export function decodeRegisterInfo(
  v: Value | undefined,
  what = "registerInfo",
): IRegisterInfo {
  const l = expectList(v, what, { min: 3 });
  const type = expectEnumName(l[2], PRODUCT_TYPES, `${what}.type`);
  return type === "FungibleAssetValue"
    ? AssetInfo.decode(v, what)
    : RegisterInfo.decode(v, what);
}

/** The arguments of `ItemProductInfo`. */
export type ItemProductInfoArgs = {
  /** The product id (or the order id when `legacy`), .NET Guid bytes. */
  productId: Uint8Array;
  /** The product's price in NCG, exactly as registered. */
  price: FungibleAssetValue;
  /** The seller's agent. */
  agentAddress: Address;
  /** The seller's avatar. */
  avatarAddress: Address;
  /** `Fungible` for materials, `NonFungible` for everything else. */
  type: ItemProductType;
  /** Whether it is an old shop order rather than a product. */
  legacy: boolean;
  /** The item's sub type. */
  itemSubType: ItemSubType;
  /** The item's tradable id (.NET Guid bytes). */
  tradableId: Uint8Array;
};

/**
 * An item on the market (lib9c `Nekoyume.Action.ItemProductInfo`). Serialized as
 * `[productId, price, agent, avatar, type, legacy, itemSubType, tradableId]`.
 */
export class ItemProductInfo {
  public readonly productId: Uint8Array;
  public readonly price: FungibleAssetValue;
  public readonly agentAddress: Address;
  public readonly avatarAddress: Address;
  public readonly type: ItemProductType;
  public readonly legacy: boolean;
  public readonly itemSubType: ItemSubType;
  public readonly tradableId: Uint8Array;

  constructor({
    productId,
    price,
    agentAddress,
    avatarAddress,
    type,
    legacy,
    itemSubType,
    tradableId,
  }: ItemProductInfoArgs) {
    checkGuid(productId, "productId");
    checkGuid(tradableId, "tradableId");
    this.productId = productId;
    this.price = price;
    this.agentAddress = agentAddress;
    this.avatarAddress = avatarAddress;
    this.type = type;
    this.legacy = legacy;
    this.itemSubType = itemSubType;
    this.tradableId = tradableId;
  }

  serialize(): Value {
    return [
      this.productId,
      encodeFungibleAssetValue(this.price),
      this.agentAddress.toBytes(),
      this.avatarAddress.toBytes(),
      this.type,
      this.legacy,
      this.itemSubType,
      this.tradableId,
    ];
  }

  /** @throws ActionDecodeError */
  static decode(v: Value | undefined, what = "productInfo"): ItemProductInfo {
    const l = expectList(v, what, { length: 8 });
    return new ItemProductInfo({
      productId: expectGuid(l[0], `${what}.productId`),
      price: decodePrice(l[1], `${what}.price`),
      agentAddress: expectAddress(l[2], `${what}.agentAddress`),
      avatarAddress: expectAddress(l[3], `${what}.avatarAddress`),
      type: expectEnumName(l[4], ITEM_PRODUCT_TYPES, `${what}.type`),
      legacy: expectBoolean(l[5], `${what}.legacy`),
      itemSubType: expectEnumName(l[6], ITEM_SUB_TYPES, `${what}.itemSubType`),
      tradableId: expectGuid(l[7], `${what}.tradableId`),
    });
  }
}

/** The arguments of `FavProductInfo`. */
export type FavProductInfoArgs = {
  /** The product id, .NET Guid bytes. */
  productId: Uint8Array;
  /** The product's price in NCG, exactly as registered. */
  price: FungibleAssetValue;
  /** The seller's agent. */
  agentAddress: Address;
  /** The seller's avatar. */
  avatarAddress: Address;
};

/**
 * A fungible asset on the market (lib9c `Nekoyume.Action.FavProductInfo`).
 * Serialized as `[productId, price, agent, avatar, "FungibleAssetValue"]`.
 * The asset itself is not in the action; it is in the product's state.
 */
export class FavProductInfo {
  public readonly productId: Uint8Array;
  public readonly price: FungibleAssetValue;
  public readonly agentAddress: Address;
  public readonly avatarAddress: Address;
  public readonly type = "FungibleAssetValue" as const;

  constructor({
    productId,
    price,
    agentAddress,
    avatarAddress,
  }: FavProductInfoArgs) {
    checkGuid(productId, "productId");
    this.productId = productId;
    this.price = price;
    this.agentAddress = agentAddress;
    this.avatarAddress = avatarAddress;
  }

  serialize(): Value {
    return [
      this.productId,
      encodeFungibleAssetValue(this.price),
      this.agentAddress.toBytes(),
      this.avatarAddress.toBytes(),
      this.type,
    ];
  }

  /** @throws ActionDecodeError */
  static decode(v: Value | undefined, what = "productInfo"): FavProductInfo {
    const l = expectList(v, what, { length: 5 });
    expectEnumName(l[4], ["FungibleAssetValue"] as const, `${what}.type`);
    return new FavProductInfo({
      productId: expectGuid(l[0], `${what}.productId`),
      price: decodePrice(l[1], `${what}.price`),
      agentAddress: expectAddress(l[2], `${what}.agentAddress`),
      avatarAddress: expectAddress(l[3], `${what}.avatarAddress`),
    });
  }
}

/** lib9c `IProductInfo`. */
export type IProductInfo = ItemProductInfo | FavProductInfo;

/**
 * lib9c `ProductFactory.DeserializeProductInfo`: `[4]` decides the class
 * (`FungibleAssetValue` → `FavProductInfo`, 5 elements; otherwise
 * `ItemProductInfo`, 8 elements). lib9c does not check the length; this does.
 * @throws ActionDecodeError
 */
export function decodeProductInfo(
  v: Value | undefined,
  what = "productInfo",
): IProductInfo {
  const l = expectList(v, what, { min: 5 });
  const type = expectEnumName(l[4], PRODUCT_TYPES, `${what}.type`);
  return type === "FungibleAssetValue"
    ? FavProductInfo.decode(v, what)
    : ItemProductInfo.decode(v, what);
}

/** Hex of a Guid / bytes, for duplicate checks. */
export function bytesKey(b: Uint8Array): string {
  return Array.from(b, (x) => x.toString(16).padStart(2, "0")).join("");
}

/**
 * Refuses a list of product infos naming the same product twice: lib9c removes
 * a product (or order) when it handles it, so the second one always fails.
 * @throws ActionDecodeError
 */
export function checkDistinctProducts(
  infos: readonly IProductInfo[],
  what: string,
): void {
  const seen = new Set<string>();
  infos.forEach((p, i) => {
    const k = bytesKey(p.productId);
    if (seen.has(k)) fail(`${what}[${i}].productId: duplicate product`);
    seen.add(k);
  });
}

/**
 * Refuses two `NonFungible` registrations of the same tradable id: lib9c
 * removes the item when it registers it, so the second one always fails.
 * @throws ActionDecodeError
 */
export function checkDistinctNonFungibles(
  infos: readonly IRegisterInfo[],
  what: string,
): void {
  const seen = new Set<string>();
  infos.forEach((r, i) => {
    if (!(r instanceof RegisterInfo) || r.type !== "NonFungible") return;
    const k = bytesKey(r.tradableId);
    if (seen.has(k)) fail(`${what}[${i}].tradableId: duplicate item`);
    seen.add(k);
  });
}
