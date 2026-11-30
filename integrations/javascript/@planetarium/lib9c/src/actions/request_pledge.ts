import type { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import { expectAddress, expectIntText, expectList } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * `RequestPledge.DefaultRefillMead` in lib9c.
 */
export const DEFAULT_REFILL_MEAD = 4;

const INT32_MAX = 2147483647;

/**
 * The arguments of the `RequestPledge` action.
 */
export type RequestPledgeArgs = {
  /**
   * The agent the signer (the patron) sponsors. It receives 1 Mead.
   */
  agentAddress: Address;

  /**
   * The amount of Mead the patron refills for the agent (a lib9c `int`).
   * Defaults to `DEFAULT_REFILL_MEAD`.
   */
  refillMead?: number;
};

/**
 * The `RequestPledge` action (`request_pledge`), signed by a patron. It
 * transfers 1 Mead (fixed in lib9c, not part of `values`) from the signer to
 * the agent and records a pledge. `values` is `[Address, Text refillMead]`.
 */
export class RequestPledge extends PolymorphicAction {
  protected readonly type_id: string = "request_pledge";

  public readonly agentAddress: Address;
  public readonly refillMead: number;

  constructor({ agentAddress, refillMead }: RequestPledgeArgs) {
    super();

    const refill = refillMead ?? DEFAULT_REFILL_MEAD;
    if (!Number.isInteger(refill) || refill < 0 || refill > INT32_MAX) {
      throw new RangeError(
        "'refillMead' must be a non-negative 32-bit integer.",
      );
    }

    this.agentAddress = agentAddress;
    this.refillMead = refill;
  }

  protected plain_value(): Value {
    // lib9c serializes `int` as decimal text.
    return [this.agentAddress.toBytes(), this.refillMead.toString()];
  }

  /**
   * Strictly decodes the `values` of a `request_pledge` action. A negative
   * refill amount is refused (lib9c does not check it).
   * @throws ActionDecodeError
   */
  static decode(values: Value): RequestPledge {
    const what = "request_pledge.values";
    const list = expectList(values, what, { length: 2 });
    return new RequestPledge({
      agentAddress: expectAddress(list[0], `${what}[0]`),
      refillMead: expectIntText(list[1], `${what}[1]`, { min: 0 }),
    });
  }
}
