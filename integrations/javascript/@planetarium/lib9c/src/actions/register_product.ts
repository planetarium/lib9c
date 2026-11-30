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
  type IRegisterInfo,
  checkDistinctNonFungibles,
  decodeRegisterInfo,
} from "../models/market.js";
import { GameAction, type GameActionArgs } from "./common.js";

/** lib9c `RegisterProduct.Capacity`. */
export const REGISTER_PRODUCT_CAPACITY = 100;

/**
 * The arguments of the `RegisterProduct` action.
 */
export type RegisterProductArgs = {
  /** The seller's avatar. */
  avatarAddress: Address;
  /** What to register (1 to 100). Each one's avatar must be `avatarAddress`. */
  registerInfos: IRegisterInfo[];
  /** Whether to use an AP potion when the avatar lacks AP. */
  chargeAp: boolean;
} & GameActionArgs;

/**
 * The `RegisterProduct` action registers items or fungible assets on the
 * market (lib9c `register_product3`).
 */
export class RegisterProduct extends GameAction {
  protected readonly type_id: string = "register_product3";

  public readonly avatarAddress: Address;
  public readonly registerInfos: IRegisterInfo[];
  public readonly chargeAp: boolean;

  constructor({
    avatarAddress,
    registerInfos,
    chargeAp,
    id,
  }: RegisterProductArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.registerInfos = registerInfos;
    this.chargeAp = chargeAp;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["r", this.registerInfos.map((r) => r.serialize())],
      ["c", this.chargeAp],
    ]);
  }

  /**
   * Strict decoder for the `values` of `register_product3`. Besides the shape,
   * it refuses what lib9c refuses before reading any state: an empty list or
   * more than 100, an info whose avatar is not `a`, and (see the model
   * decoders) bad counts and prices. It also refuses the same `NonFungible`
   * item twice, which always fails.
   * @throws ActionDecodeError
   */
  static decode(values: Value): RegisterProduct {
    const what = "register_product3";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "r", "c"],
      what,
    );
    const avatarAddress = expectAddress(d.get("a"), `${what}.a`);
    const registerInfos = expectList(d.get("r"), `${what}.r`, {
      min: 1,
      max: REGISTER_PRODUCT_CAPACITY,
    }).map((v, i) => {
      const info = decodeRegisterInfo(v, `${what}.r[${i}]`);
      if (!info.avatarAddress.equals(avatarAddress)) {
        fail(`${what}.r[${i}].avatarAddress: must be the action's avatar`);
      }
      return info;
    });
    checkDistinctNonFungibles(registerInfos, `${what}.r`);
    return new RegisterProduct({
      id,
      avatarAddress,
      registerInfos,
      chargeAp: expectBoolean(d.get("c"), `${what}.c`),
    });
  }
}
