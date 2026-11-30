import { type Value, areValuesEqual, decode } from "@planetarium/bencodex";
import { AuraSummon } from "./actions/aura_summon.js";
import type { PolymorphicAction } from "./actions/common.js";
import { CostumeSummon } from "./actions/costume_summon.js";
import { PetEnhancement } from "./actions/pet_enhancement.js";
import { RuneEnhancement } from "./actions/rune_enhancement.js";
import { RuneSummon } from "./actions/rune_summon.js";
import { Synthesize } from "./actions/synthesize.js";
import { UnlockRuneSlot } from "./actions/unlock_rune_slot.js";
import { expectRecord, expectText, fail } from "./decoding.js";

/**
 * Builds an action instance from its `values`. Must throw `ActionDecodeError`
 * (via the helpers in `decoding.ts`) on anything it does not fully understand.
 */
export type ActionValuesDecoder = (values: Value) => PolymorphicAction;

/**
 * type_id → decoder. One entry per action class that has a static
 * `decode(values)`. Only these exact type_ids are decodable; any other
 * version of an action is refused.
 */
const DECODERS: Readonly<Record<string, ActionValuesDecoder>> = {
  runeEnhancement2: RuneEnhancement.decode,
  unlock_rune_slot: UnlockRuneSlot.decode,
  aura_summon: AuraSummon.decode,
  rune_summon: RuneSummon.decode,
  costume_summon: CostumeSummon.decode,
  synthesize: Synthesize.decode,
  pet_enhancement: PetEnhancement.decode,
};

/** type_ids `decodeAction` understands. */
export const decodableTypeIds = (): readonly string[] => Object.keys(DECODERS);

/**
 * Decode a polymorphic action (`{type_id, values}`, as bytes or a Bencodex
 * value) into its action class. Strict: the decoded action must re-encode to
 * exactly the input, so an unknown key, an extra list element or a
 * non-canonical value is refused even where lib9c itself would ignore it.
 * @throws ActionDecodeError
 */
export function decodeAction(input: Uint8Array | Value): PolymorphicAction {
  const value =
    input instanceof Uint8Array
      ? decode(input, { onInvalidKeyOrder: "error" })
      : input;
  const record = expectRecord(value, ["type_id", "values"], "action");
  const typeId = expectText(record.get("type_id"), "action.type_id");
  const decoder = Object.prototype.hasOwnProperty.call(DECODERS, typeId)
    ? DECODERS[typeId]
    : undefined;
  if (!decoder) fail(`unsupported type_id ${JSON.stringify(typeId)}`);
  const action = decoder(record.get("values") as Value);
  if (!areValuesEqual(action.bencode(), value)) {
    fail(`${typeId}: values are not in the canonical form`);
  }
  return action;
}
