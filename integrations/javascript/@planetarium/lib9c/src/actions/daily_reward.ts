import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import { expectAddress, expectGameActionRecord } from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type DailyRewardArgs = {
  avatarAddress: Address;
} & GameActionArgs;

/**
 * The `DailyReward` action is used to claim the daily reward.
 */
export class DailyReward extends GameAction {
  protected readonly type_id: string = "daily_reward7";

  /**
   * The address of the avatar to claim the daily reward.
   */
  public readonly avatarAddress: Address;

  /**
   * Create a new `DailyReward` action.
   * @param params The arguments of the `DailyReward` action.
   */
  constructor({ avatarAddress, id }: DailyRewardArgs) {
    super({ id });

    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([["a", this.avatarAddress.toBytes()]]);
  }

  /**
   * Strictly decode the `values` of a `daily_reward7` action
   * (`DailyReward.LoadPlainValueInternal`): exactly `id` and `a`.
   * @throws ActionDecodeError
   */
  static decode(values: Value): DailyReward {
    const what = "daily_reward7";
    const { values: d, id } = expectGameActionRecord(values, ["a"], what);
    return new DailyReward({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
    });
  }
}
