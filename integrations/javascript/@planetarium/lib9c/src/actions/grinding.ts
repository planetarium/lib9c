import { Buffer } from "buffer";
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
  expectGuid,
  expectList,
  fail,
} from "../decoding.js";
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
    const seen = new Set<string>();
    const equipmentIds = expectList(d.get("e"), `${what}.e`).map((v, i) => {
      const guid = expectGuid(v, `${what}.e[${i}]`);
      const hex = Buffer.from(guid).toString("hex");
      if (seen.has(hex)) fail(`${what}.e[${i}]: duplicate equipment id`);
      seen.add(hex);
      return guid;
    });
    return new Grinding({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      equipmentIds,
      chargeAp: expectBoolean(d.get("c"), `${what}.c`),
    });
  }
}
