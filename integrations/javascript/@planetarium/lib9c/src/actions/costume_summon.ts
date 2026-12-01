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
 * The arguments of the `CostumeSummon` action.
 */
export type CostumeSummonArgs = {
  /** The avatar that summons and receives the costumes. */
  avatarAddress: Address;
  /** The summon group (`CostumeSummonSheet` group id). */
  groupId: number;
  /** How many times to summon: 1, 10 or 100. */
  summonCount: number;
} & GameActionArgs;

/**
 * The `CostumeSummon` action (`costume_summon`) summons costumes from a
 * group, consuming the group's material from the avatar's inventory and NCG
 * from the agent, `summonCount` times.
 * `values` is `{"id": Guid, "aa": Address, "gid": Integer, "sc": Integer}`.
 */
export class CostumeSummon extends GameAction {
  protected readonly type_id: string = "costume_summon";

  public readonly avatarAddress: Address;
  public readonly groupId: number;
  public readonly summonCount: number;

  constructor({ avatarAddress, groupId, summonCount, id }: CostumeSummonArgs) {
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
   * Strictly decodes the `values` of a `costume_summon` action
   * (`CostumeSummon.LoadPlainValueInternal`). Stricter than lib9c: a summon
   * count other than 1, 10 or 100 is refused (lib9c fails it in `Execute`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): CostumeSummon {
    const what = "costume_summon";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["aa", "gid", "sc"],
      what,
    );
    return new CostumeSummon({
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
