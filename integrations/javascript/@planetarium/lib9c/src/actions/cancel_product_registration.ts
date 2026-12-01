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
  type IProductInfo,
  checkDistinctProducts,
  decodeProductInfo,
} from "../models/market.js";
import { GameAction, type GameActionArgs } from "./common.js";

/** lib9c `CancelProductRegistration.Capacity`. */
export const CANCEL_PRODUCT_REGISTRATION_CAPACITY = 100;

/**
 * The arguments of the `CancelProductRegistration` action.
 */
export type CancelProductRegistrationArgs = {
  /** The seller's avatar. */
  avatarAddress: Address;
  /** The products to take down (1 to 100). Each one's avatar must be `avatarAddress`. */
  productInfos: IProductInfo[];
  /** Whether to use an AP potion when the avatar lacks AP. */
  chargeAp: boolean;
} & GameActionArgs;

/**
 * The `CancelProductRegistration` action takes the seller's own products off
 * the market (lib9c `cancel_product_registration2`).
 */
export class CancelProductRegistration extends GameAction {
  protected readonly type_id: string = "cancel_product_registration2";

  public readonly avatarAddress: Address;
  public readonly productInfos: IProductInfo[];
  public readonly chargeAp: boolean;

  constructor({
    avatarAddress,
    productInfos,
    chargeAp,
    id,
  }: CancelProductRegistrationArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.productInfos = productInfos;
    this.chargeAp = chargeAp;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["p", this.productInfos.map((p) => p.serialize())],
      ["c", this.chargeAp],
    ]);
  }

  /**
   * Strict decoder for the `values` of `cancel_product_registration2`.
   * Besides the shape, it refuses what lib9c refuses before reading any
   * state: an empty list or more than 100, and a product whose avatar is not
   * `a`. It also refuses the same product twice, which always fails.
   * @throws ActionDecodeError
   */
  static decode(values: Value): CancelProductRegistration {
    const what = "cancel_product_registration2";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "p", "c"],
      what,
    );
    const avatarAddress = expectAddress(d.get("a"), `${what}.a`);
    const productInfos = expectList(d.get("p"), `${what}.p`, {
      min: 1,
      max: CANCEL_PRODUCT_REGISTRATION_CAPACITY,
    }).map((v, i) => {
      const info = decodeProductInfo(v, `${what}.p[${i}]`);
      if (!info.avatarAddress.equals(avatarAddress)) {
        fail(`${what}.p[${i}].avatarAddress: must be the action's avatar`);
      }
      return info;
    });
    checkDistinctProducts(productInfos, `${what}.p`);
    return new CancelProductRegistration({
      id,
      avatarAddress,
      productInfos,
      chargeAp: expectBoolean(d.get("c"), `${what}.c`),
    });
  }
}
