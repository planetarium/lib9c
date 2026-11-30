import type { Address } from "@planetarium/account";
import type { Value } from "@planetarium/bencodex";
import { expectAddress } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

export type ApprovePledgeArgs = {
  patronAddress: Address;
};

/**
 * The `ApprovePledge` action (`approve_pledge`), signed by the sponsored
 * agent to accept a patron's pledge. `values` is the patron `Address` itself
 * (binary, not a list).
 */
export class ApprovePledge extends PolymorphicAction {
  protected readonly type_id: string = "approve_pledge";

  public readonly patronAddress: Address;

  constructor({ patronAddress }: ApprovePledgeArgs) {
    super();

    this.patronAddress = patronAddress;
  }

  protected plain_value(): Value {
    return this.patronAddress.toBytes();
  }

  /**
   * Strictly decodes the `values` of an `approve_pledge` action.
   * @throws ActionDecodeError
   */
  static decode(values: Value): ApprovePledge {
    return new ApprovePledge({
      patronAddress: expectAddress(values, "approve_pledge.values"),
    });
  }
}
