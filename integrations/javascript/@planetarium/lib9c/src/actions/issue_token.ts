import type { Address } from "@planetarium/account";
import { RecordView, type Value } from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectBoolean,
  expectInteger,
  expectList,
  expectRecord,
  fail,
} from "../decoding.js";
import { PolymorphicAction } from "./common.js";

const INT32_MIN = -2147483648n;
const INT32_MAX = 2147483647n;

/**
 * An item (material) to wrap into a token: `(int id, int count, bool tradable)`.
 */
export type IssueTokenItem = {
  /** The material's item id (sheet id). */
  id: number;
  /** How many to take from the avatar's inventory. */
  count: number;
  /** Whether to take the tradable or the non-tradable material. */
  tradable: boolean;
};

/**
 * The arguments of the `IssueToken` action.
 */
export type IssueTokenArgs = {
  /**
   * The avatar whose inventory (and, for currencies other than NCG, CRYSTAL,
   * GARAGE and Mead, balance) the assets are taken from.
   * Note: `IssueToken.Execute` discards the result of
   * `CheckAvatarAddrIsContainedInAgent`, so lib9c does not appear to check
   * that this avatar belongs to the signer; a confirmation UI should.
   */
  avatarAddress: Address;

  /**
   * Fungible asset values to burn and re-mint to the signer as `FAV__<ticker>`.
   */
  fungibleAssetValues: FungibleAssetValue[];

  /**
   * Items to remove from the avatar and mint to the signer as
   * `Item_T_<id>` / `Item_NT_<id>`.
   */
  items: IssueTokenItem[];
};

/**
 * The `IssueToken` action wraps fungible asset values and materials into
 * tokens minted to the signer, and charges a GARAGE fee. It has no `id`.
 */
export class IssueToken extends PolymorphicAction {
  protected readonly type_id: string = "issue_token";

  public readonly avatarAddress: Address;
  public readonly fungibleAssetValues: FungibleAssetValue[];
  public readonly items: IssueTokenItem[];

  /**
   * Create a new `IssueToken` action.
   * @param params The arguments of the `IssueToken` action.
   * @throws RangeError if an item id or count is not a 32-bit integer.
   */
  constructor({ avatarAddress, fungibleAssetValues, items }: IssueTokenArgs) {
    super();

    for (const item of items) {
      for (const n of [item.id, item.count]) {
        if (
          !Number.isInteger(n) ||
          BigInt(n) < INT32_MIN ||
          BigInt(n) > INT32_MAX
        ) {
          throw new RangeError("item id and count must be 32-bit integers.");
        }
      }
    }

    this.avatarAddress = avatarAddress;
    this.fungibleAssetValues = fungibleAssetValues;
    this.items = items;
  }

  /**
   * Decode the `values` of an `issue_token` action (`IssueToken.LoadPlainValue`):
   * `{a: avatar, f: [fav, ...], i: [[id, count, tradable], ...]}`. Both lists
   * may be empty. Negative amounts and counts are refused; ids and counts
   * must fit in `int` (lib9c casts them).
   * @throws ActionDecodeError
   */
  static decode(values: Value): IssueToken {
    const what = "issue_token";
    const d = expectRecord(values, ["a", "f", "i"], what);
    const fungibleAssetValues = expectList(d.get("f"), `${what}.f`).map(
      (v, i) => {
        const value = decodeFungibleAssetValue(v, `${what}.f[${i}]`);
        if (value.rawValue < 0n) fail(`${what}.f[${i}]: negative amount`);
        return value;
      },
    );
    const items = expectList(d.get("i"), `${what}.i`).map((v, i) => {
      const w = `${what}.i[${i}]`;
      const t = expectList(v, w, { length: 3 });
      const id = expectInteger(t[0], `${w}[0]`);
      if (id < INT32_MIN || id > INT32_MAX) fail(`${w}[0]: out of range`);
      const count = expectInteger(t[1], `${w}[1]`);
      if (count < 0n || count > INT32_MAX) fail(`${w}[1]: out of range`);
      return {
        id: Number(id),
        count: Number(count),
        tradable: expectBoolean(t[2], `${w}[2]`),
      };
    });
    return new IssueToken({
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      fungibleAssetValues,
      items,
    });
  }

  protected plain_value(): Value {
    return new RecordView(
      {
        a: this.avatarAddress.toBytes(),
        f: this.fungibleAssetValues.map((v) => encodeFungibleAssetValue(v)),
        i: this.items.map(({ id, count, tradable }) => [
          BigInt(id),
          BigInt(count),
          tradable,
        ]),
      },
      "text",
    );
  }
}
