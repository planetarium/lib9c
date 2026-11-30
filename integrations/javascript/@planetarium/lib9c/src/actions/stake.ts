import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
  isDictionary,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectInteger,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `Stake` action.
 */
export type StakeArgs = {
  amount: bigint;
  avatarAddress: Address | null;
} & GameActionArgs;

/**
 * The `Stake` action is used to stake the NCG.
 */
export class Stake extends GameAction {
  protected readonly type_id: string = "stake3";

  /**
   * The amount of NCG to stake.
   */
  public readonly amount: bigint;

  /**
   * The address of avatar to claim reward.
   */
  public readonly avatarAddress: Address | null;

  /**
   * Create a new `Stake` action.
   * @param params The arguments of the `Stake` action.
   */
  constructor({ amount, avatarAddress, id }: StakeArgs) {
    super({ id });

    this.amount = amount;
    this.avatarAddress = avatarAddress || null;
  }

  /**
   * Decode the `values` of a `stake3` action (`Stake.LoadPlainValueInternal`):
   * `{id, am: Integer}` or `{id, am: Integer, saa: avatar}`. `am` is the
   * target total stake in NCG (not an increment); a negative one is refused.
   * @throws ActionDecodeError
   */
  static decode(values: Value): Stake {
    const what = "stake3";
    const hasAvatar = isDictionary(values) && values.has("saa");
    const { values: d, id } = expectGameActionRecord(
      values,
      hasAvatar ? ["am", "saa"] : ["am"],
      what,
    );
    const amount = expectInteger(d.get("am"), `${what}.am`);
    if (amount < 0n) fail(`${what}.am: must not be negative`);
    return new Stake({
      id,
      amount,
      avatarAddress: hasAvatar
        ? expectAddress(d.get("saa"), `${what}.saa`)
        : null,
    });
  }

  protected plain_value_internal(): Dictionary {
    if (this.avatarAddress == null) {
      return new BencodexDictionary([["am", this.amount]]);
    }
    return new BencodexDictionary([
      ["am", this.amount],
      ["saa", this.avatarAddress.toBytes()],
    ]);
  }
}
