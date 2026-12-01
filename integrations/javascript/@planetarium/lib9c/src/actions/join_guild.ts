import type { Address } from "@planetarium/account";
import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { expectAddress, expectRecord } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The arguments of the `JoinGuild` action.
 */
export type JoinGuildArgs = {
  /**
   * The guild to join.
   */
  guildAddress: Address;
};

/**
 * The `JoinGuild` action (`join_guild`). The signer joins the guild and all
 * of its staked GUILD_GOLD is delegated to the guild's validator.
 * `values` is `{"ga": Address}`.
 */
export class JoinGuild extends PolymorphicAction {
  protected readonly type_id: string = "join_guild";

  /**
   * The guild to join.
   */
  public readonly guildAddress: Address;

  constructor({ guildAddress }: JoinGuildArgs) {
    super();

    this.guildAddress = guildAddress;
  }

  protected plain_value(): Value {
    return new BencodexDictionary([["ga", this.guildAddress.toBytes()]]);
  }

  /**
   * Strictly decodes the `values` of a `join_guild` action.
   * @throws ActionDecodeError
   */
  static decode(values: Value): JoinGuild {
    const what = "join_guild.values";
    const d = expectRecord(values, ["ga"], what);
    return new JoinGuild({
      guildAddress: expectAddress(d.get("ga"), `${what}.ga`),
    });
  }
}
