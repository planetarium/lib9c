import type { Address } from "@planetarium/account";
import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { expectAddress, expectRecord } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The arguments of the `MoveGuild` action.
 */
export type MoveGuildArgs = {
  /**
   * The guild to move to.
   */
  guildAddress: Address;
};

/**
 * The `MoveGuild` action (`move_guild`). The signer leaves its current guild
 * for the given one and its whole delegation is redelegated to the new
 * guild's validator. `values` is `{"ga": Address}`.
 */
export class MoveGuild extends PolymorphicAction {
  protected readonly type_id: string = "move_guild";

  /**
   * The guild to move to.
   */
  public readonly guildAddress: Address;

  constructor({ guildAddress }: MoveGuildArgs) {
    super();

    this.guildAddress = guildAddress;
  }

  protected plain_value(): Value {
    return new BencodexDictionary([["ga", this.guildAddress.toBytes()]]);
  }

  /**
   * Strictly decodes the `values` of a `move_guild` action.
   * @throws ActionDecodeError
   */
  static decode(values: Value): MoveGuild {
    const what = "move_guild.values";
    const d = expectRecord(values, ["ga"], what);
    return new MoveGuild({
      guildAddress: expectAddress(d.get("ga"), `${what}.ga`),
    });
  }
}
