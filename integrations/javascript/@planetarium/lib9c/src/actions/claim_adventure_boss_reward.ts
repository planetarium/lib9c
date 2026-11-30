import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import { expectAddress, expectGameActionRecord } from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type ClaimAdventureBossRewardArgs = {
  /** The avatar that receives the rewards. */
  avatarAddress: Address;
} & GameActionArgs;

/**
 * The `claim_adventure_boss_reward` action (lib9c
 * `Nekoyume.Action.AdventureBoss.ClaimAdventureBossReward`): claims every
 * claimable adventure boss reward (bounty and explore rewards) of the avatar.
 */
export class ClaimAdventureBossReward extends GameAction {
  protected readonly type_id: string = "claim_adventure_boss_reward";

  public readonly avatarAddress: Address;

  constructor({ avatarAddress, id }: ClaimAdventureBossRewardArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([["a", this.avatarAddress.toBytes()]]);
  }

  /**
   * Strictly decodes the `values` of a `claim_adventure_boss_reward` action:
   * exactly `id` and `a` (Address).
   * @throws ActionDecodeError
   */
  static decode(v: Value): ClaimAdventureBossReward {
    const what = "claim_adventure_boss_reward";
    const { values: d, id } = expectGameActionRecord(v, ["a"], what);
    return new ClaimAdventureBossReward({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
    });
  }
}
