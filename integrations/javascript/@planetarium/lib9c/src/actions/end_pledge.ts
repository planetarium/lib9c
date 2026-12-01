import type { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import { expectAddress } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The arguments of the `EndPledge` action.
 */
export type EndPledgeArgs = {
  /**
   * The sponsored agent whose pledge ends.
   */
  agentAddress: Address;
};

/**
 * The `EndPledge` action (`end_pledge`). Only the pledge's patron can sign it;
 * the agent's whole Mead balance goes back to the patron and the pledge is
 * removed. `values` is the agent `Address` itself (binary, not a list).
 */
export class EndPledge extends PolymorphicAction {
  protected readonly type_id: string = "end_pledge";

  public readonly agentAddress: Address;

  constructor({ agentAddress }: EndPledgeArgs) {
    super();

    this.agentAddress = agentAddress;
  }

  protected plain_value(): Value {
    return this.agentAddress.toBytes();
  }

  /**
   * Strictly decodes the `values` of an `end_pledge` action.
   * @throws ActionDecodeError
   */
  static decode(values: Value): EndPledge {
    return new EndPledge({
      agentAddress: expectAddress(values, "end_pledge.values"),
    });
  }
}
