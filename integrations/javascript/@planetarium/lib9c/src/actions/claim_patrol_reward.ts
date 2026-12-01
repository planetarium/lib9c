import type { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import { expectAddress } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The arguments of the `ClaimPatrolReward` action.
 */
export type ClaimPatrolRewardArgs = {
  /**
   * The avatar that receives the patrol reward. It must belong to the signer.
   */
  avatarAddress: Address;
};

/**
 * The `ClaimPatrolReward` action (`claim_patrol_reward`). Mints the patrol
 * reward for the avatar's level (items into the inventory, currencies to the
 * avatar) and records the claim block. An `ActionBase` action: `values` is
 * the bare avatar address (20-byte binary), not a dictionary.
 */
export class ClaimPatrolReward extends PolymorphicAction {
  protected readonly type_id: string = "claim_patrol_reward";

  /**
   * The avatar that receives the patrol reward.
   */
  public readonly avatarAddress: Address;

  constructor({ avatarAddress }: ClaimPatrolRewardArgs) {
    super();

    this.avatarAddress = avatarAddress;
  }

  protected plain_value(): Value {
    return this.avatarAddress.toBytes();
  }

  /**
   * Strictly decodes the `values` of a `claim_patrol_reward` action
   * (a 20-byte address).
   * @throws ActionDecodeError
   */
  static decode(values: Value): ClaimPatrolReward {
    return new ClaimPatrolReward({
      avatarAddress: expectAddress(values, "claim_patrol_reward.values"),
    });
  }
}
