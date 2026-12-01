import type { Value } from "@planetarium/bencodex";
import { expectInteger, expectList, fail } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The arguments of the `UndelegateValidator` action.
 */
export type UndelegateValidatorArgs = {
  /**
   * The delegation share to undelegate (a raw share, not an amount).
   */
  share: bigint;
};

/**
 * The `UndelegateValidator` action (`undelegate_validator`). The signer must
 * be a validator; it undelegates a share from its own validator.
 * `values` is `[Integer share]`.
 */
export class UndelegateValidator extends PolymorphicAction {
  protected readonly type_id: string = "undelegate_validator";

  /**
   * The delegation share to undelegate.
   */
  public readonly share: bigint;

  constructor({ share }: UndelegateValidatorArgs) {
    super();

    this.share = share;
  }

  protected plain_value(): Value {
    return [this.share];
  }

  /**
   * Strictly decodes the `values` of an `undelegate_validator` action. Only a
   * positive share is accepted (lib9c rejects anything else when it executes
   * the action).
   * @throws ActionDecodeError
   */
  static decode(values: Value): UndelegateValidator {
    const what = "undelegate_validator.values";
    const list = expectList(values, what, { length: 1 });
    const share = expectInteger(list[0], `${what}[0]`);
    if (share <= 0n) fail(`${what}[0]: share must be positive`);
    return new UndelegateValidator({ share });
  }
}
