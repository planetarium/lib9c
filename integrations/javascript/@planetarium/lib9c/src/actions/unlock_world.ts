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
  expectList,
} from "../decoding.js";
import { expectDistinct } from "../integer_fields.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `UnlockWorld` action.
 */
export type UnlockWorldArgs = {
  /** World ids to unlock. */
  worldIds: readonly number[];
  avatarAddress: Address;
} & GameActionArgs;

/**
 * The `UnlockWorld` action (`unlock_world2`). Unlocks worlds, paying the sum
 * of their `WorldUnlockSheet` CRYSTAL costs. `values` is
 * `{"id": Guid, "w": [worldId...], "a": avatarAddress}` where the ids are
 * decimal Text.
 */
export class UnlockWorld extends GameAction {
  protected readonly type_id: string = "unlock_world2";

  public readonly worldIds: readonly number[];
  public readonly avatarAddress: Address;

  constructor({ worldIds, avatarAddress, id }: UnlockWorldArgs) {
    super({ id });

    this.worldIds = [...worldIds];
    this.avatarAddress = avatarAddress;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["w", this.worldIds.map((i) => i.toString())],
      ["a", this.avatarAddress.toBytes()],
    ]);
  }

  /**
   * Strictly decodes the `values` of an `unlock_world2` action. World ids
   * must be distinct (lib9c refuses a repeated id in `Execute`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): UnlockWorld {
    const what = "unlock_world2.values";
    const { values: d, id } = expectGameActionRecord(values, ["w", "a"], what);
    const worldIds = expectList(d.get("w"), `${what}.w`).map((v, i) =>
      expectIntText(v, `${what}.w[${i}]`),
    );
    expectDistinct(worldIds, (w) => w, `${what}.w`);
    return new UnlockWorld({
      id,
      worldIds,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
    });
  }
}
