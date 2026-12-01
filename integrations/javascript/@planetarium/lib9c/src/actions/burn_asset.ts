import type { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectList,
  expectText,
  fail,
} from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/** `BurnAsset.MemoMaxLength`: the memo must be shorter than this. */
const MEMO_MAX_LENGTH = 80;

/**
 * The arguments of the `BurnAsset` action.
 */
export type BurnAssetArgs = {
  /**
   * The account to burn from: the signer itself or one of its avatars.
   */
  owner: Address;

  /**
   * The amount to burn. Only a currency without minters can be burned.
   */
  amount: FungibleAssetValue;

  /**
   * The memo. Required (may be empty), shorter than 80 characters.
   */
  memo: string;
};

/**
 * The `BurnAsset` action burns (destroys) a fungible asset value of the
 * signer or one of its avatars. It has no `id`; its `values` is a list.
 */
export class BurnAsset extends PolymorphicAction {
  protected readonly type_id: string = "burn_asset";

  public readonly owner: Address;
  public readonly amount: FungibleAssetValue;
  public readonly memo: string;

  /**
   * Create a new `BurnAsset` action.
   * @param params The arguments of the `BurnAsset` action.
   * @throws RangeError if the memo is 80 characters or longer.
   */
  constructor({ owner, amount, memo }: BurnAssetArgs) {
    super();

    if (memo.length >= MEMO_MAX_LENGTH) {
      throw new RangeError(
        `'memo' must be shorter than ${MEMO_MAX_LENGTH} characters.`,
      );
    }

    this.owner = owner;
    this.amount = amount;
    this.memo = memo;
  }

  /**
   * Decode the `values` of a `burn_asset` action (`BurnAsset.LoadPlainValue`):
   * `[owner, fav, memo]`, exactly. A negative amount and a memo lib9c refuses
   * (80 characters or longer) are refused.
   * @throws ActionDecodeError
   */
  static decode(values: Value): BurnAsset {
    const what = "burn_asset";
    const list = expectList(values, `${what}.values`, { length: 3 });
    const owner = expectAddress(list[0], `${what}.values[0]`);
    const amount = decodeFungibleAssetValue(list[1], `${what}.values[1]`);
    // Zero is accepted on purpose: it is shown as it is, and Libplanet refuses
    // to burn a non-positive amount when executing, so nothing moves.
    if (amount.rawValue < 0n) fail(`${what}.values[1]: negative amount`);
    const memo = expectText(list[2], `${what}.values[2]`);
    // .NET string length and JS string length both count UTF-16 code units.
    if (memo.length >= MEMO_MAX_LENGTH)
      fail(`${what}.values[2]: memo too long`);
    return new BurnAsset({ owner, amount, memo });
  }

  protected plain_value(): Value {
    return [
      this.owner.toBytes(),
      encodeFungibleAssetValue(this.amount),
      this.memo,
    ];
  }
}
