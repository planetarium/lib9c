import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
  areValuesEqual,
} from "@planetarium/bencodex";
import {
  type Currency,
  type FungibleAssetValue,
  encodeCurrency,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import {
  decodeFungibleAssetValue,
  expectAddress,
  expectGameActionRecord,
  fail,
} from "../decoding.js";
import { MINTERLESS_NCG, NCG } from "../models/currencies.js";
import { expectInt32Integer } from "./adventure_boss_common.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type WantedArgs = {
  /** The adventure boss season to put the bounty on. */
  season: bigint;
  /** The bounty, in NCG. Transferred from the signer to the season's bounty board. */
  bounty: FungibleAssetValue;
  /** The avatar that puts the bounty. */
  avatarAddress: Address;
} & GameActionArgs;

const isNcg = (currency: Currency): boolean => {
  const encoded = encodeCurrency(currency);
  return (
    areValuesEqual(encoded, encodeCurrency(NCG)) ||
    areValuesEqual(encoded, encodeCurrency(MINTERLESS_NCG))
  );
};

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
    if (bounty.rawValue < 0n) fail(`${what}.b: negative bounty`);
    return new Wanted({
      id,
      season: expectInt32Integer(d.get("s"), `${what}.s`),
      bounty,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
    });
  }
}
