import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectText,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `RedeemCode` action.
 */
export type RedeemCodeArgs = {
  /**
   * The redeem code: the hex of a 32-byte private key.
   */
  code: string;

  /**
   * The avatar that receives the reward. It must belong to the signer.
   */
  avatarAddress: Address;
} & GameActionArgs;

/**
 * The form `RedeemCodeState.Redeem` can use: `ByteUtil.ParseHex` of a 32-byte
 * private key.
 */
const REDEEM_CODE = /^[0-9a-fA-F]{64}$/;

/**
 * The `RedeemCode` action (`redeem_code3`). Redeems a code for the rewards of
 * its `RedeemRewardSheet` row: items into the avatar's inventory and NCG from
 * the gold currency address to the signer.
 * `values` is `{"id": Guid, "Code": text, "AvatarAddress": Address}`.
 */
export class RedeemCode extends GameAction {
  protected readonly type_id: string = "redeem_code3";

  /**
   * The redeem code.
   */
  public readonly code: string;

  /**
   * The avatar that receives the reward.
   */
  public readonly avatarAddress: Address;

  constructor({ code, avatarAddress, id }: RedeemCodeArgs) {
    super({ id });

    this.code = code;
    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["Code", this.code],
      ["AvatarAddress", this.avatarAddress.toBytes()],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `redeem_code3` action. Stricter than
   * lib9c: the code must be 64 hex digits, the only form the redeem can use,
   * so arbitrary text never reaches a confirmation screen.
   * @throws ActionDecodeError
   */
  static decode(values: Value): RedeemCode {
    const what = "redeem_code3.values";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["Code", "AvatarAddress"],
      what,
    );
    const code = expectText(d.get("Code"), `${what}.Code`);
    if (!REDEEM_CODE.test(code)) {
      fail(`${what}.Code: expected 64 hex digits`);
    }
    return new RedeemCode({
      id,
      code,
      avatarAddress: expectAddress(
        d.get("AvatarAddress"),
        `${what}.AvatarAddress`,
      ),
    });
  }
}
