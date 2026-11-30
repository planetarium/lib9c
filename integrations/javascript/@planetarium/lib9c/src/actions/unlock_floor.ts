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
import { expectInt32Integer } from "./adventure_boss_common.js";
import { GameAction, type GameActionArgs } from "./common.js";

export type UnlockFloorArgs = {
  /** The current adventure boss season. */
  season: bigint;
  /** The explorer avatar. */
  avatarAddress: Address;
  /**
   * `true` pays the unlock cost in NCG (from the signer's agent), `false`
   * pays it in Golden Dust (material 600201, from the avatar's inventory).
   */
  useNcg: boolean;
} & GameActionArgs;

/**
 * The `unlock_floor` action (lib9c `Nekoyume.Action.AdventureBoss.UnlockFloor`):
 * opens the next 5 adventure boss floors, paid in NCG or Golden Dust.
 */
export class UnlockFloor extends GameAction {
  protected readonly type_id: string = "unlock_floor";

  public readonly season: bigint;
  public readonly avatarAddress: Address;
  public readonly useNcg: boolean;

  constructor({ season, avatarAddress, useNcg, id }: UnlockFloorArgs) {
    super({ id });
    this.season = season;
    this.avatarAddress = avatarAddress;
    this.useNcg = useNcg;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["s", this.season],
      ["a", this.avatarAddress.toBytes()],
      ["u", this.useNcg],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `unlock_floor` action: exactly `id`,
   * `s` (Integer, int32), `a` (Address) and `u` (Boolean).
   * @throws ActionDecodeError
   */
  static decode(v: Value): UnlockFloor {
    const what = "unlock_floor";
    const { values: d, id } = expectGameActionRecord(v, ["s", "a", "u"], what);
    return new UnlockFloor({
      id,
      season: expectInt32Integer(d.get("s"), `${what}.s`),
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      useNcg: expectBoolean(d.get("u"), `${what}.u`),
    });
  }
}
