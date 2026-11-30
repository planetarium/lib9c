import type { Value } from "@planetarium/bencodex";
import { expectNull } from "../decoding.js";
import { PolymorphicAction } from "./common.js";

/**
 * The `QuitGuild` action (`quit_guild`). The signer leaves its guild and its
 * whole delegation starts unbonding. `values` is `null`.
 */
export class QuitGuild extends PolymorphicAction {
  protected readonly type_id: string = "quit_guild";

  protected plain_value(): Value {
    return null;
  }

  /**
   * Strictly decodes the `values` of a `quit_guild` action (must be null).
   * @throws ActionDecodeError
   */
  static decode(values: Value): QuitGuild {
    expectNull(values, "quit_guild.values");
    return new QuitGuild();
  }
}
