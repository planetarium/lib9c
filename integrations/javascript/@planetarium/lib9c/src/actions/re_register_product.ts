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
  expectList,
  fail,
} from "../decoding.js";
import {
  AssetInfo,
  type FavProductInfo,
  ItemProductInfo,
  RegisterInfo,
  bytesKey,
  checkDistinctNonFungibles,
  checkDistinctProducts,
  decodeProductInfo,
  decodeRegisterInfo,
} from "../models/market.js";
import { GameAction, type GameActionArgs } from "./common.js";

/** lib9c `ReRegisterProduct.Capacity`. */
export const RE_REGISTER_PRODUCT_CAPACITY = 100;

/**
 * One re-registration: the product to take down and how to register it again.
 * An item product is registered again as the same item, a fungible asset
 * product as a fungible asset.
 */
export type ReRegisterInfo =
  | [ItemProductInfo, RegisterInfo]
  | [FavProductInfo, AssetInfo];

/**
 * The arguments of the `ReRegisterProduct` action.
 */
export type ReRegisterProductArgs = {
  /** The seller's avatar. */
  avatarAddress: Address;
  /** The re-registrations (1 to 100). Both sides' avatars must be `avatarAddress`. */
  reRegisterInfos: ReRegisterInfo[];
  /** Whether to use an AP potion when the avatar lacks AP. */
  chargeAp: boolean;
} & GameActionArgs;

/**
 * The `ReRegisterProduct` action takes the seller's own products off the
 * market and registers them again, usually at a new price (lib9c
 * `re_register_product2`).
 */
export class ReRegisterProduct extends GameAction {
  protected readonly type_id: string = "re_register_product2";

  public readonly avatarAddress: Address;
  public readonly reRegisterInfos: ReRegisterInfo[];
  public readonly chargeAp: boolean;

  constructor({
    avatarAddress,
    reRegisterInfos,
    chargeAp,
    id,
  }: ReRegisterProductArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.reRegisterInfos = reRegisterInfos;
    this.chargeAp = chargeAp;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      [
        "r",
        this.reRegisterInfos.map(([product, register]) => [
          product.serialize(),
          register.serialize(),
        ]),
      ],
      ["c", this.chargeAp],
    ]);
  }

  /**
   * Strict decoder for the `values` of `re_register_product2`. Besides the
   * shape, it refuses what lib9c refuses before reading any state: an empty
   * list or more than 100, a product or registration whose avatar is not `a`,
   * and (see the model decoders) bad counts and prices. It also refuses the
   * same product twice and the same `NonFungible` item twice, which always
   * fail.
   *
   * lib9c does not check that the registration is the product it takes down:
   * the product's item goes back to the inventory and then whatever the
   * registration names is listed. To keep a confirmation screen from showing
   * one item while another is listed, this refuses a pair unless an item
   * product is registered again as the same item (same tradable id and type)
   * and a fungible asset product as a fungible asset, as the game client
   * always builds it.
   * @throws ActionDecodeError
   */
  static decode(values: Value): ReRegisterProduct {
    const what = "re_register_product2";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "r", "c"],
      what,
    );
    const avatarAddress = expectAddress(d.get("a"), `${what}.a`);
    const reRegisterInfos = expectList(d.get("r"), `${what}.r`, {
      min: 1,
      max: RE_REGISTER_PRODUCT_CAPACITY,
    }).map((v, i): ReRegisterInfo => {
      const at = `${what}.r[${i}]`;
      const pair = expectList(v, at, { length: 2 });
      const product = decodeProductInfo(pair[0], `${at}[0]`);
      const register = decodeRegisterInfo(pair[1], `${at}[1]`);
      if (!product.avatarAddress.equals(avatarAddress)) {
        fail(`${at}[0].avatarAddress: must be the action's avatar`);
      }
      if (!register.avatarAddress.equals(avatarAddress)) {
        fail(`${at}[1].avatarAddress: must be the action's avatar`);
      }
      if (product instanceof ItemProductInfo) {
        if (
          !(register instanceof RegisterInfo) ||
          register.type !== product.type ||
          bytesKey(register.tradableId) !== bytesKey(product.tradableId)
        ) {
          fail(`${at}: an item product must be registered as the same item`);
        }
        return [product, register];
      }
      if (!(register instanceof AssetInfo)) {
        fail(`${at}: an asset product must be registered as an asset`);
      }
      return [product, register];
    });
    checkDistinctProducts(
      reRegisterInfos.map(([p]) => p),
      `${what}.r`,
    );
    checkDistinctNonFungibles(
      reRegisterInfos.map(([, r]) => r),
      `${what}.r`,
    );
    return new ReRegisterProduct({
      id,
      avatarAddress,
      reRegisterInfos,
      chargeAp: expectBoolean(d.get("c"), `${what}.c`),
    });
  }
}
