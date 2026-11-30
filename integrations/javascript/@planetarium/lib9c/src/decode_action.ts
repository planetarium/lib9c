import { type Value, areValuesEqual, decode } from "@planetarium/bencodex";
import { Battle } from "./actions/battle.js";
import { ClaimRaidReward } from "./actions/claim_raid_reward.js";
import { ClaimWorldBossReward } from "./actions/claim_world_boss_reward.js";
import type { PolymorphicAction } from "./actions/common.js";
import { EventDungeonBattleSweep } from "./actions/event_dungeon_battle_sweep.js";
import { HackAndSlashRandomBuff } from "./actions/hack_and_slash_random_buff.js";
import { InfiniteTowerBattle } from "./actions/infinite_tower_battle.js";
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
  battle: Battle.decode,
  infinite_tower_battle: InfiniteTowerBattle.decode,
  hack_and_slash_random_buff: HackAndSlashRandomBuff.decode,
  claim_world_boss_reward: ClaimWorldBossReward.decode,
  claim_raid_reward: ClaimRaidReward.decode,
  event_dungeon_battle_sweep: EventDungeonBattleSweep.decode,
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
