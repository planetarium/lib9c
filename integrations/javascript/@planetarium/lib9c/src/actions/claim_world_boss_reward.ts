import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import { expectAddress, expectGameActionRecord } from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type ClaimWorldBossRewardArgs = {
  avatarAddress: Address;
} & GameActionArgs;

/**
 * Claims the previous world boss season's contribution reward
 * (`Lib9c/Action/ClaimWorldBossReward.cs`). Spends nothing.
 */
export class ClaimWorldBossReward extends GameAction {
  protected readonly type_id: string = "claim_world_boss_reward";

  public readonly avatarAddress: Address;

  constructor({ avatarAddress, id }: ClaimWorldBossRewardArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([["a", this.avatarAddress.toBytes()]]);
  }

  /** @throws ActionDecodeError */
  static decode(v: Value): ClaimWorldBossReward {
    const w = "claim_world_boss_reward";
    const { values, id } = expectGameActionRecord(v, ["a"], w);
    return new ClaimWorldBossReward({
      id,
      avatarAddress: expectAddress(values.get("a"), `${w}.a`),
    });
  }
}
