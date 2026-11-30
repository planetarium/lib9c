import type { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  expectAddress,
  expectGameActionRecord,
  expectInteger,
  expectList,
  fail,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `RapidCombination` action.
 */
export type RapidCombinationArgs = {
  /** The avatar that owns the combination slots. */
  avatarAddress: Address;
  /** The slots to finish at once, each once. lib9c writes them sorted. */
  slotIndexList: number[];
} & GameActionArgs;

const INT32_MIN = -2147483648n;
const INT32_MAX = 2147483647n;

/**
 * The `RapidCombination` action finishes crafting slots at once, spending
 * hourglasses.
 */
export class RapidCombination extends GameAction {
  protected readonly type_id: string = "rapid_combination10";

  public readonly avatarAddress: Address;
  public readonly slotIndexList: number[];

  constructor({ avatarAddress, slotIndexList, id }: RapidCombinationArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.slotIndexList = slotIndexList;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["s", this.slotIndexList.map((i) => BigInt(i))],
    ]);
  }

  /**
   * Strictly decode the `values` of a `rapid_combination10` action
   * (`RapidCombination.LoadPlainValueInternal`): exactly `id`, `a`, and `s`
   * (a list of bencodex **integers**). A repeated slot is refused, because
   * lib9c silently handles it once.
   * @throws ActionDecodeError
   */
  static decode(values: Value): RapidCombination {
    const what = "rapid_combination10";
    const { values: d, id } = expectGameActionRecord(values, ["a", "s"], what);
    const seen = new Set<number>();
    const slotIndexList = expectList(d.get("s"), `${what}.s`).map((v, i) => {
      const n = expectInteger(v, `${what}.s[${i}]`);
      if (n < INT32_MIN || n > INT32_MAX) fail(`${what}.s[${i}]: out of range`);
      if (seen.has(Number(n))) fail(`${what}.s[${i}]: duplicate slot`);
      seen.add(Number(n));
      return Number(n);
    });
    return new RapidCombination({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      slotIndexList,
    });
  }
}
