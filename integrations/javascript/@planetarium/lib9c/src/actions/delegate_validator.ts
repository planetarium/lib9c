import { type Value, areValuesEqual } from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeCurrency,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import { decodeFungibleAssetValue, expectList, fail } from "../decoding.js";
import { GUILD_GOLD } from "../models/currencies.js";
import { PolymorphicAction } from "./common.js";

/**
 * The arguments of the `DelegateValidator` action.
 */
export type DelegateValidatorArgs = {
  /**
   * The amount of GUILD_GOLD the signer (a validator) delegates to itself.
   */
  amount: FungibleAssetValue;
};

/**
 * The `DelegateValidator` action (`delegate_validator`). The signer must be a
 * validator; it delegates its own GUILD_GOLD to its own validator.
 * `values` is `[FungibleAssetValue]`.
 */
export class DelegateValidator extends PolymorphicAction {
  protected readonly type_id: string = "delegate_validator";

  /**
   * The amount of GUILD_GOLD to delegate.
   */
  public readonly amount: FungibleAssetValue;

  constructor({ amount }: DelegateValidatorArgs) {
    super();

    this.amount = amount;
  }

  protected plain_value(): Value {
    return [encodeFungibleAssetValue(this.amount)];
  }

  /**
   * Strictly decodes the `values` of a `delegate_validator` action. Only a
   * positive GUILD_GOLD amount is accepted (lib9c rejects anything else when
   * it executes the action).
   * @throws ActionDecodeError
   */
  static decode(values: Value): DelegateValidator {
    const what = "delegate_validator.values";
    const list = expectList(values, what, { length: 1 });
    const amount = decodeFungibleAssetValue(list[0], `${what}[0]`);
    if (
      !areValuesEqual(
        encodeCurrency(amount.currency),
        encodeCurrency(GUILD_GOLD),
      )
    ) {
      fail(`${what}[0]: currency must be GUILD_GOLD`);
    }
    if (amount.rawValue <= 0n) fail(`${what}[0]: amount must be positive`);
    return new DelegateValidator({ amount });
  }
}
