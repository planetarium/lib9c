import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectBoolean,
  expectGameActionRecord,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type HackAndSlashRandomBuffArgs = {
  avatarAddress: Address;
  /** Advanced gacha (10 draws) instead of normal (5 draws); costs more CRYSTAL. */
  advancedGacha: boolean;
} & GameActionArgs;

/**
 * Stage random buff gacha (`Lib9c/Action/HackAndSlashRandomBuff.cs`). Pays
 * CRYSTAL from the signer.
 */
export class HackAndSlashRandomBuff extends GameAction {
  protected readonly type_id: string = "hack_and_slash_random_buff";

  public readonly avatarAddress: Address;
  public readonly advancedGacha: boolean;

  constructor({
    avatarAddress,
    advancedGacha,
    id,
  }: HackAndSlashRandomBuffArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.advancedGacha = advancedGacha;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["adv", this.advancedGacha],
    ]);
  }

  /** @throws ActionDecodeError */
  static decode(v: Value): HackAndSlashRandomBuff {
    const w = "hack_and_slash_random_buff";
    const { values, id } = expectGameActionRecord(v, ["a", "adv"], w);
    return new HackAndSlashRandomBuff({
      id,
      avatarAddress: expectAddress(values.get("a"), `${w}.a`),
      advancedGacha: expectBoolean(values.get("adv"), `${w}.adv`),
    });
  }
}
