import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import { expectAddress, expectGameActionRecord } from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type ClaimRaidRewardArgs = {
  avatarAddress: Address;
} & GameActionArgs;

/**
 * Claims the world boss rank rewards (`Lib9c/Action/ClaimRaidReward.cs`).
 * Spends nothing.
 */
export class ClaimRaidReward extends GameAction {
  protected readonly type_id: string = "claim_raid_reward";

  public readonly avatarAddress: Address;

  constructor({ avatarAddress, id }: ClaimRaidRewardArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([["a", this.avatarAddress.toBytes()]]);
  }

  /** @throws ActionDecodeError */
  static decode(v: Value): ClaimRaidReward {
    const w = "claim_raid_reward";
    const { values, id } = expectGameActionRecord(v, ["a"], w);
    return new ClaimRaidReward({
      id,
      avatarAddress: expectAddress(values.get("a"), `${w}.a`),
    });
  }
}
