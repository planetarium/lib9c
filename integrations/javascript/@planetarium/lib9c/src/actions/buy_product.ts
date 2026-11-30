import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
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

/** lib9c `BuyProduct.Capacity`. */
export const BUY_PRODUCT_CAPACITY = 20;

/**
 * The arguments of the `BuyProduct` action.
 */
export type BuyProductArgs = {
  /** The buyer's avatar. */
  avatarAddress: Address;
  /** The products to buy (1 to 20), exactly as they are on the market. */
  productInfos: IProductInfo[];
} & GameActionArgs;

/**
 * The `BuyProduct` action buys products from the market (lib9c
 * `buy_product3`). The signer's agent pays each price; the item or asset goes
 * to the buyer's avatar.
 */
export class BuyProduct extends GameAction {
  protected readonly type_id: string = "buy_product3";

  public readonly avatarAddress: Address;
  public readonly productInfos: IProductInfo[];

  constructor({ avatarAddress, productInfos, id }: BuyProductArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.productInfos = productInfos;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["p", this.productInfos.map((p) => p.serialize())],
    ]);
  }

  /**
   * Strict decoder for the `values` of `buy_product3` (no `c` key). Besides
   * the shape, it refuses what lib9c refuses before reading any state: an
   * empty list or more than 20, and a product sold by the buying avatar. It
   * also refuses the same product twice, which always fails.
   * @throws ActionDecodeError
   */
  static decode(values: Value): BuyProduct {
    const what = "buy_product3";
    const { values: d, id } = expectGameActionRecord(values, ["a", "p"], what);
    const avatarAddress = expectAddress(d.get("a"), `${what}.a`);
    const productInfos = expectList(d.get("p"), `${what}.p`, {
      min: 1,
      max: BUY_PRODUCT_CAPACITY,
    }).map((v, i) => {
      const info = decodeProductInfo(v, `${what}.p[${i}]`);
      if (info.avatarAddress.equals(avatarAddress)) {
        fail(`${what}.p[${i}].avatarAddress: cannot buy from oneself`);
      }
      return info;
    });
    checkDistinctProducts(productInfos, `${what}.p`);
    return new BuyProduct({ id, avatarAddress, productInfos });
  }
}
