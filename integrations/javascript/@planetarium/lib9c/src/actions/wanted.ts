import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  type FungibleAssetValue,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectGameActionRecord,
  expectInt32Integer,
  fail,
  isNcg,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type WantedArgs = {
  /** The adventure boss season to put the bounty on. */
  season: bigint;
  /** The bounty, in NCG. Transferred from the signer to the season's bounty board. */
  bounty: FungibleAssetValue;
  /** The avatar that puts the bounty. */
  avatarAddress: Address;
} & GameActionArgs;

/**
 * The `wanted` action (lib9c `Nekoyume.Action.AdventureBoss.Wanted`): puts a
 * bounty (NCG) on an adventure boss season.
 */
export class Wanted extends GameAction {
  protected readonly type_id: string = "wanted";

  public readonly season: bigint;
  public readonly bounty: FungibleAssetValue;
  public readonly avatarAddress: Address;

  constructor({ season, bounty, avatarAddress, id }: WantedArgs) {
    super({ id });
    this.season = season;
    this.bounty = bounty;
    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["s", this.season],
      ["b", encodeFungibleAssetValue(this.bounty)],
      ["a", this.avatarAddress.toBytes()],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `wanted` action: exactly `id`, `s`
   * (Integer, int32), `b` (FungibleAssetValue) and `a` (Address). The bounty
   * must be NCG (the Odin form with its minter, or the minterless Heimdall
   * form; lib9c only accepts the gold currency) and not negative.
   * @throws ActionDecodeError
   */
  static decode(v: Value): Wanted {
    const what = "wanted";
    const { values: d, id } = expectGameActionRecord(v, ["s", "b", "a"], what);
    const bounty = decodeFungibleAssetValue(d.get("b"), `${what}.b`);
    if (!isNcg(bounty.currency)) fail(`${what}.b: bounty must be NCG`);
    // Zero (or any amount below the minimum bounty) is accepted on purpose:
    // it is shown as it is, and lib9c refuses a bounty under
    // `AdventureBossMinBounty` when executing.
    if (bounty.rawValue < 0n) fail(`${what}.b: negative bounty`);
    return new Wanted({
      id,
      season: BigInt(expectInt32Integer(d.get("s"), `${what}.s`)),
      bounty,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
    });
  }
}
