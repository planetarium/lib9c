import type { Value } from "@planetarium/bencodex";
import { expectNull } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The guild `ClaimReward` action (`claim_reward`, lib9c
 * `Nekoyume.Action.Guild.ClaimReward`). The signer claims its accumulated
 * delegation rewards from its guild's validator. `values` is `null`.
 */
export class ClaimReward extends PolymorphicAction {
  protected readonly type_id: string = "claim_reward";

  protected plain_value(): Value {
    return null;
  }

  /**
   * Strictly decodes the `values` of a `claim_reward` action (must be null).
   * @throws ActionDecodeError
   */
  static decode(values: Value): ClaimReward {
    expectNull(values, "claim_reward.values");
    return new ClaimReward();
  }
}
