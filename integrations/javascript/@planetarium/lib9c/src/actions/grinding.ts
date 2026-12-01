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
import { decodeGuidList } from "../models/guid_list.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `Grinding` action.
 */
export type GrindingArgs = {
  avatarAddress: Address;
  equipmentIds: Array<Uint8Array>;
  chargeAp: boolean;
} & GameActionArgs;

export class Grinding extends GameAction {
  protected readonly type_id: string = "grinding2";

  public readonly avatarAddress: Address;
  public readonly equipmentIds: Array<Uint8Array>;
  public readonly chargeAp: boolean;

  constructor({ avatarAddress, equipmentIds, chargeAp, id }: GrindingArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.equipmentIds = equipmentIds;
    this.chargeAp = chargeAp;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["e", this.equipmentIds.map((id) => id)],
      ["c", this.chargeAp],
    ]);
  }

  /**
   * Strictly decode the `values` of a `grinding2` action
   * (`Grinding.LoadPlainValueInternal`): exactly `id`, `a`, `e`, `c`.
   * A repeated equipment id is refused (lib9c refuses it when executing).
   * @throws ActionDecodeError
   */
  static decode(values: Value): Grinding {
    const what = "grinding2";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "e", "c"],
      what,
    );
    // Kept in the given order: lib9c does not sort it.
    const equipmentIds = decodeGuidList(d.get("e"), `${what}.e`, {
      sorted: false,
    });
    return new Grinding({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      equipmentIds,
      chargeAp: expectBoolean(d.get("c"), `${what}.c`),
    });
  }
}
