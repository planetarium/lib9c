import type { Value } from "@planetarium/bencodex";
import { expectNull } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The guild `ClaimUnbonded` action (`claim_unbonded`, lib9c
 * `Nekoyume.Action.Guild.ClaimUnbonded`). Releases the signer's unbondings
 * whose unbonding period is over. `values` is `null`.
 */
export class ClaimUnbonded extends PolymorphicAction {
  protected readonly type_id: string = "claim_unbonded";

  protected plain_value(): Value {
    return null;
  }

  /**
   * Strictly decodes the `values` of a `claim_unbonded` action (must be null).
   * @throws ActionDecodeError
   */
  static decode(values: Value): ClaimUnbonded {
    expectNull(values, "claim_unbonded.values");
    return new ClaimUnbonded();
  }
}
