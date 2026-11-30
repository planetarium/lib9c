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
import { checkSummonCount } from "./growth_decoding.js";

/**
 * The arguments of the `AuraSummon` action.
 */
export type AuraSummonArgs = {
  /** The avatar that summons and receives the auras. */
  avatarAddress: Address;
  /** The summon group (`EquipmentSummonSheet` group id). */
  groupId: number;
  /** How many times to summon: 1, 10 or 100. */
  summonCount: number;
} & GameActionArgs;

/**
 * The `AuraSummon` action (`aura_summon`) summons equipment (auras) from a
 * group, consuming the group's material from the avatar's inventory and NCG
 * from the agent, `summonCount` times.
 * `values` is `{"id": Guid, "aa": Address, "gid": int, "sc": int}`; unlike
 * `rune_summon` and `costume_summon`, both ints are **text**.
 */
export class AuraSummon extends GameAction {
  protected readonly type_id: string = "aura_summon";

  public readonly avatarAddress: Address;
  public readonly groupId: number;
  public readonly summonCount: number;

  constructor({ avatarAddress, groupId, summonCount, id }: AuraSummonArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.groupId = groupId;
    this.summonCount = summonCount;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["aa", this.avatarAddress.toBytes()],
      ["gid", this.groupId.toString()],
      ["sc", this.summonCount.toString()],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `aura_summon` action
   * (`AuraSummon.LoadPlainValueInternal`). Stricter than lib9c: a summon
   * count other than 1, 10 or 100 is refused (lib9c fails it in `Execute`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): AuraSummon {
    const what = "aura_summon";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["aa", "gid", "sc"],
      what,
    );
    return new AuraSummon({
      id,
      avatarAddress: expectAddress(d.get("aa"), `${what}.aa`),
      groupId: expectIntText(d.get("gid"), `${what}.gid`),
      summonCount: checkSummonCount(
        expectIntText(d.get("sc"), `${what}.sc`),
        `${what}.sc`,
      ),
    });
  }
}
