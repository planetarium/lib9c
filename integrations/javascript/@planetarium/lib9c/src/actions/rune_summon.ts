import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectInt32Integer,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";
import { checkSummonCount } from "./growth_decoding.js";

/**
 * The arguments of the `RuneSummon` action.
 */
export type RuneSummonArgs = {
  /** The avatar that summons and receives the runes. */
  avatarAddress: Address;
  /** The summon group (`RuneSummonSheet` group id). */
  groupId: number;
  /** How many times to summon: 1, 10 or 100. */
  summonCount: number;
} & GameActionArgs;

/**
 * The `RuneSummon` action (`rune_summon`) summons runes from a group,
 * consuming the group's material from the avatar's inventory and NCG from
 * the agent, `summonCount` times.
 * `values` is `{"id": Guid, "aa": Address, "gid": Integer, "sc": Integer}`.
 */
export class RuneSummon extends GameAction {
  protected readonly type_id: string = "rune_summon";

  public readonly avatarAddress: Address;
  public readonly groupId: number;
  public readonly summonCount: number;

  constructor({ avatarAddress, groupId, summonCount, id }: RuneSummonArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.groupId = groupId;
    this.summonCount = summonCount;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["aa", this.avatarAddress.toBytes()],
      ["gid", BigInt(this.groupId)],
      ["sc", BigInt(this.summonCount)],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `rune_summon` action
   * (`RuneSummon.LoadPlainValueInternal`). Stricter than lib9c: a summon
   * count other than 1, 10 or 100 is refused (lib9c fails it in `Execute`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): RuneSummon {
    const what = "rune_summon";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["aa", "gid", "sc"],
      what,
    );
    return new RuneSummon({
      id,
      avatarAddress: expectAddress(d.get("aa"), `${what}.aa`),
      groupId: expectInt32Integer(d.get("gid"), `${what}.gid`),
      summonCount: checkSummonCount(
        expectInt32Integer(d.get("sc"), `${what}.sc`),
        `${what}.sc`,
      ),
    });
  }
}
