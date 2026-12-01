import type { Address } from "@planetarium/account";
import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { expectAddress, expectRecord } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

export type MakeGuildArgs = {
  validatorAddress: Address;
};

/**
 * The `MakeGuild` action (`make_guild`). The signer becomes the master of a
 * new guild (its address is generated while the action is executed) bound to
 * the given validator. `values` is `{"va": Address}`.
 */
export class MakeGuild extends PolymorphicAction {
  protected readonly type_id: string = "make_guild";

  /**
   * The validator the new guild delegates to.
   */
  public readonly validatorAddress: Address;

  constructor({ validatorAddress }: MakeGuildArgs) {
    super();

    this.validatorAddress = validatorAddress;
  }

  protected plain_value(): Value {
    const validatorAddressKey = "va" as const;

    return new BencodexDictionary([
      [validatorAddressKey, this.validatorAddress.toBytes()],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `make_guild` action.
   * @throws ActionDecodeError
   */
  static decode(values: Value): MakeGuild {
    const what = "make_guild.values";
    const d = expectRecord(values, ["va"], what);
    return new MakeGuild({
      validatorAddress: expectAddress(d.get("va"), `${what}.va`),
    });
  }
}
