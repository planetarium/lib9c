import { type Value, areValuesEqual, decode } from "@planetarium/bencodex";
import { ChargeActionPoint } from "./actions/charge_action_point.js";
import { ClaimStakeReward } from "./actions/claim_stake_reward.js";
import { CombinationConsumable } from "./actions/combination_consumable.js";
import { CombinationEquipment } from "./actions/combination_equipment.js";
import type { PolymorphicAction } from "./actions/common.js";
import { CreateAvatar } from "./actions/create_avatar.js";
import { DailyReward } from "./actions/daily_reward.js";
import { Grinding } from "./actions/grinding.js";
import { ItemEnhancement } from "./actions/item_enhancement.js";
import { RapidCombination } from "./actions/rapid_combination.js";
import { TransferAsset } from "./actions/transfer_asset.js";
import { TransferAssets } from "./actions/transfer_assets.js";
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
  daily_reward7: DailyReward.decode,
  create_avatar11: CreateAvatar.decode,
  claim_stake_reward9: ClaimStakeReward.decode,
  charge_action_point3: ChargeActionPoint.decode,
  item_enhancement14: ItemEnhancement.decode,
  combination_equipment17: CombinationEquipment.decode,
  combination_consumable9: CombinationConsumable.decode,
  rapid_combination10: RapidCombination.decode,
  grinding2: Grinding.decode,
  transfer_asset5: TransferAsset.decode,
  transfer_assets3: TransferAssets.decode,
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
