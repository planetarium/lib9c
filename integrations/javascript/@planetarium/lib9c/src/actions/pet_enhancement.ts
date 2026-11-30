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
} from "../decoding.js";
import { GameAction, type GameActionArgs } from "./common.js";

/**
 * The arguments of the `PetEnhancement` action.
 */
export type PetEnhancementArgs = {
  /** The avatar that owns (or summons) the pet. */
  avatarAddress: Address;
  /** The pet (`PetSheet` id). */
  petId: number;
  /** The level to raise the pet to; must be above its current level. */
  targetLevel: number;
} & GameActionArgs;

/**
 * The `PetEnhancement` action (`pet_enhancement`) raises a pet to
 * `targetLevel` (level 0 → 1 summons it), burning NCG from the agent and
 * soul stones from the avatar for every level in between.
 * `values` is `{"id": Guid, "a": Address, "p": int, "t": int}`; both ints
 * are text.
 */
export class PetEnhancement extends GameAction {
  protected readonly type_id: string = "pet_enhancement";

  public readonly avatarAddress: Address;
  public readonly petId: number;
  public readonly targetLevel: number;

  constructor({ avatarAddress, petId, targetLevel, id }: PetEnhancementArgs) {
    super({ id });
    this.avatarAddress = avatarAddress;
    this.petId = petId;
    this.targetLevel = targetLevel;
  }

  protected plain_value_internal(): Dictionary {
    return new BencodexDictionary([
      ["a", this.avatarAddress.toBytes()],
      ["p", this.petId.toString()],
      ["t", this.targetLevel.toString()],
    ]);
  }

  /**
   * Strictly decodes the `values` of a `pet_enhancement` action
   * (`PetEnhancement.LoadPlainValueInternal`). Stricter than lib9c: a target
   * level below 1 is refused (lib9c fails it in `Execute`).
   * @throws ActionDecodeError
   */
  static decode(values: Value): PetEnhancement {
    const what = "pet_enhancement";
    const { values: d, id } = expectGameActionRecord(
      values,
      ["a", "p", "t"],
      what,
    );
    return new PetEnhancement({
      id,
      avatarAddress: expectAddress(d.get("a"), `${what}.a`),
      petId: expectIntText(d.get("p"), `${what}.p`),
      targetLevel: expectIntText(d.get("t"), `${what}.t`, { min: 1 }),
    });
  }
}
