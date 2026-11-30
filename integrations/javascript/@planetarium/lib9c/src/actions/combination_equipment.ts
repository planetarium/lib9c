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
  expectIntText,
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `CombinationEquipment` action.
 */
export type CombinationEquipmentArgs = {
  /** The avatar that crafts. */
  avatarAddress: Address;
  /** The combination slot. */
  slotIndex: number;
  /** The equipment recipe. */
  recipeId: number;
  /** The sub recipe, or `null` for none. */
  subRecipeId: number | null;
  /** Pay for missing materials with CRYSTAL. */
  payByCrystal: boolean;
  /** Super craft with hammer points (paid with CRYSTAL). */
  useHammerPoint: boolean;
  /** The pet to use, or `null` for none. */
  petId: number | null;
} & GameActionArgs;

/**
 * The `CombinationEquipment` action crafts an equipment.
 */
export class CombinationEquipment extends GameAction {
  protected readonly type_id: string = "combination_equipment17";

  public readonly avatarAddress: Address;
  public readonly slotIndex: number;
  public readonly recipeId: number;
  public readonly subRecipeId: number | null;
  public readonly payByCrystal: boolean;
  public readonly useHammerPoint: boolean;
  public readonly petId: number | null;

  constructor({
    avatarAddress,
    slotIndex,
    recipeId,
    subRecipeId,
    payByCrystal,
    useHammerPoint,
    petId,
    id,
  }: CombinationEquipmentArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.slotIndex = slotIndex;
    this.recipeId = recipeId;
    this.subRecipeId = subRecipeId;
    this.payByCrystal = payByCrystal;
    this.useHammerPoint = useHammerPoint;
    this.petId = petId;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["s", this.slotIndex.toString()],
      ["r", this.recipeId.toString()],
      ["i", this.subRecipeId === null ? null : this.subRecipeId.toString()],
      ["p", this.payByCrystal],
      ["h", this.useHammerPoint],
      ["pid", this.petId === null ? null : this.petId.toString()],
    ]);
  }

  /**
   * Strictly decode the `values` of a `combination_equipment17` action
   * (`CombinationEquipment.LoadPlainValueInternal`): all seven keys are
   * required; `i` and `pid` are int text or null.
   * @throws ActionDecodeError
   */
  static decode(values: Value): CombinationEquipment {
    const what = "combination_equipment17";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "s", "r", "i", "p", "h", "pid"],
      what,
    );
    const nullableInt = (key: string): number | null => {
      const v = d.get(key);
      return v === null ? null : expectIntText(v, `${what}.${key}`);
    };
    return new CombinationEquipment({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      slotIndex: expectIntText(d.get("s"), `${what}.s`),
      recipeId: expectIntText(d.get("r"), `${what}.r`),
      subRecipeId: nullableInt("i"),
      payByCrystal: expectBoolean(d.get("p"), `${what}.p`),
      useHammerPoint: expectBoolean(d.get("h"), `${what}.h`),
      petId: nullableInt("pid"),
    });
  }
}
