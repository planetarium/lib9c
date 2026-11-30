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
import { compareDotnetGuid, expectInt32Integer } from "./growth_decoding.js";

/**
 * `ItemSubType`s `Synthesize` accepts as material (`Synthesize.EnableSubTypes`).
 */
export const SYNTHESIZE_ITEM_SUB_TYPES = {
  FullCostume: 1,
  Aura: 19,
  Grimoire: 20,
} as const;

/** `Grade` (lib9c `Nekoyume.Model.EnumType.Grade`) is `Normal = 1` … `Ultimate = 9`. */
const GRADE_MIN = 1;
const GRADE_MAX = 9;

/**
 * The arguments of the `Synthesize` action.
 */
export type SynthesizeArgs = {
  /** The avatar that owns the materials and receives the results. */
  avatarAddress: Address;
  /**
   * The items consumed as materials (.NET Guids, `Guid.ToByteArray()`
   * order). lib9c writes them sorted by `Guid.CompareTo`; so does this class.
   */
  materialIds: Uint8Array[];
  /** Whether to use an AP stone when action points run short. */
  chargeAp: boolean;
  /** The grade (`Grade`) of every material. */
  materialGradeId: number;
  /** The item sub type (`ItemSubType`) of every material. */
  materialItemSubTypeId: number;
} & GameActionArgs;

/**
 * The `Synthesize` action (`synthesize`) destroys material items of one
 * grade and sub type and creates new items, spending action points (or an AP
 * stone when `chargeAp` is set).
 * `values` is `{"id": Guid, "m": [Guid], "c": Boolean, "a": Address,
 * "g": Integer, "i": Integer}`.
 */
export class Synthesize extends GameAction {
  protected readonly type_id: string = "synthesize";

  public readonly avatarAddress: Address;
  public readonly materialIds: Uint8Array[];
  public readonly chargeAp: boolean;
  public readonly materialGradeId: number;
  public readonly materialItemSubTypeId: number;

  constructor({
    avatarAddress,
    materialIds,
    chargeAp,
    materialGradeId,
    materialItemSubTypeId,
    id,
  }: SynthesizeArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.materialIds = [...materialIds].sort(compareDotnetGuid);
    this.chargeAp = chargeAp;
    this.materialGradeId = materialGradeId;
    this.materialItemSubTypeId = materialItemSubTypeId;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["m", this.materialIds.map((m) => m)],
      ["c", this.chargeAp],
      ["a", this.avatarAddress.toBytes()],
      ["g", BigInt(this.materialGradeId)],
      ["i", BigInt(this.materialItemSubTypeId)],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `synthesize` action
   * (`Synthesize.LoadPlainValueInternal`). Stricter than lib9c:
   * - `m` must be non-empty and strictly ascending in `Guid.CompareTo` order,
   *   the order lib9c writes. This also refuses a repeated material id (lib9c
   *   would fail it in `Execute`, but the number of destroyed items would be
   *   shown wrong).
   * - `g` must be a `Grade` (1-9) and `i` one of the sub types `Execute`
   *   accepts (FullCostume 1, Aura 19, Grimoire 20); lib9c fails any other
   *   value in `Execute`.
   * @throws ActionDecodeError
   */
  static decode(values: Value): Synthesize {
    const what = "synthesize";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["m", "c", "a", "g", "i"],
      what,
    );

    const materialIds = expectList(d.get("m"), `${what}.m`, { min: 1 }).map(
      (v, i) => expectGuid(v, `${what}.m[${i}]`),
    );
    for (let i = 1; i < materialIds.length; i++) {
      if (compareDotnetGuid(materialIds[i - 1], materialIds[i]) >= 0) {
        fail(`${what}.m[${i}]: not in ascending order or repeated`);
      }
    }

    const materialItemSubTypeId = expectInt32Integer(d.get("i"), `${what}.i`);
    if (
      !(Object.values(SYNTHESIZE_ITEM_SUB_TYPES) as number[]).includes(
        materialItemSubTypeId,
      )
    ) {
      fail(`${what}.i: not a synthesizable item sub type`);
    }

    return new Synthesize({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      materialIds,
      chargeAp: expectBoolean(d.get("c"), `${what}.c`),
      materialGradeId: expectInt32Integer(d.get("g"), `${what}.g`, {
        min: GRADE_MIN,
        max: GRADE_MAX,
      }),
      materialItemSubTypeId,
    });
  }
}
