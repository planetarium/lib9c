import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectIntText,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `RuneEnhancement` action.
 */
export type RuneEnhancementArgs = {
  /** The avatar whose rune is enhanced. */
  avatarAddress: Address;
  /** The rune to enhance (`RuneSheet` id). */
  runeId: number;
  /** How many levels to try, each paying its own cost. Defaults to 1. */
  tryCount?: number;
} & GameActionArgs;

/**
 * The `RuneEnhancement` action (`runeEnhancement2`) tries to raise a rune's
 * level `tryCount` times, burning NCG and crystal from the agent and rune
 * stones from the avatar for every try.
 * `values` is `{"id": Guid, "a": Address, "r": int, "t": int}`; both ints
 * are text.
 */
export class RuneEnhancement extends GameAction {
  protected readonly type_id: string = "runeEnhancement2";

  public readonly avatarAddress: Address;
  public readonly runeId: number;
  public readonly tryCount: number;

  constructor({ avatarAddress, runeId, tryCount, id }: RuneEnhancementArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.runeId = runeId;
    this.tryCount = tryCount ?? 1;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["r", this.runeId.toString()],
      ["t", this.tryCount.toString()],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `runeEnhancement2` action
   * (`RuneEnhancement.LoadPlainValueInternal`). Stricter than lib9c: a try
   * count below 1 is refused (lib9c fails it in `Execute`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): RuneEnhancement {
    const what = "runeEnhancement2";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "r", "t"],
      what,
    );
    return new RuneEnhancement({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      runeId: expectIntText(d.get("r"), `${what}.r`),
      tryCount: expectIntText(d.get("t"), `${what}.t`, { min: 1 }),
    });
  }
}
