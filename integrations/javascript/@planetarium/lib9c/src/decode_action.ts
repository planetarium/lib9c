import {
  type Value,
  areValuesEqual,
  decode,
  encode,
} from "@planetarium/bencodex";
import { ActivateCollection } from "./actions/activate_collection.js";
import { ApprovePledge } from "./actions/approve_pledge.js";
import { AuraSummon } from "./actions/aura_summon.js";
import { Battle } from "./actions/battle.js";
import { BattleArena } from "./actions/battle_arena.js";
import { BurnAsset } from "./actions/burn_asset.js";
import { BuyProduct } from "./actions/buy_product.js";
import { CancelProductRegistration } from "./actions/cancel_product_registration.js";
import { ChargeActionPoint } from "./actions/charge_action_point.js";
import { ClaimAdventureBossReward } from "./actions/claim_adventure_boss_reward.js";
import { ClaimGifts } from "./actions/claim_gifts.js";
import { ClaimItems } from "./actions/claim_items.js";
import { ClaimPatrolReward } from "./actions/claim_patrol_reward.js";
import { ClaimRaidReward } from "./actions/claim_raid_reward.js";
import { ClaimReward } from "./actions/claim_reward.js";
import { ClaimStakeReward } from "./actions/claim_stake_reward.js";
import { ClaimUnbonded } from "./actions/claim_unbonded.js";
import { ClaimWorldBossReward } from "./actions/claim_world_boss_reward.js";
import { CombinationConsumable } from "./actions/combination_consumable.js";
import { CombinationEquipment } from "./actions/combination_equipment.js";
import type { PolymorphicAction } from "./actions/common.js";
import { CostumeSummon } from "./actions/costume_summon.js";
import { CreateAvatar } from "./actions/create_avatar.js";
import { CustomEquipmentCraft } from "./actions/custom_equipment_craft.js";
import { DailyReward } from "./actions/daily_reward.js";
import { DelegateValidator } from "./actions/delegate_validator.js";
import { DeliverToOtherGarages } from "./actions/deliver_to_others_garages.js";
import { EndPledge } from "./actions/end_pledge.js";
import { EventConsumableItemCrafts } from "./actions/event_consumable_item_crafts.js";
import { EventDungeonBattle } from "./actions/event_dungeon_battle.js";
import { EventDungeonBattleSweep } from "./actions/event_dungeon_battle_sweep.js";
import { EventMaterialItemCrafts } from "./actions/event_material_item_crafts.js";
import { ExploreAdventureBoss } from "./actions/explore_adventure_boss.js";
import { Grinding } from "./actions/grinding.js";
import { HackAndSlash } from "./actions/hack_and_slash.js";
import { HackAndSlashRandomBuff } from "./actions/hack_and_slash_random_buff.js";
import { HackAndSlashSweep } from "./actions/hack_and_slash_sweep.js";
import { InfiniteTowerBattle } from "./actions/infinite_tower_battle.js";
import { IssueToken } from "./actions/issue_token.js";
import { ItemEnhancement } from "./actions/item_enhancement.js";
import { JoinArena } from "./actions/join_arena.js";
import { JoinGuild } from "./actions/join_guild.js";
import { LoadIntoMyGarages } from "./actions/load_into_my_garages.js";
import { MakeGuild } from "./actions/make_guild.js";
import { MoveGuild } from "./actions/move_guild.js";
import { PetEnhancement } from "./actions/pet_enhancement.js";
import { QuitGuild } from "./actions/quit_guild.js";
import { Raid } from "./actions/raid.js";
import { RapidCombination } from "./actions/rapid_combination.js";
import { ReRegisterProduct } from "./actions/re_register_product.js";
import { RedeemCode } from "./actions/redeem_code.js";
import { RegisterProduct } from "./actions/register_product.js";
import { RequestPledge } from "./actions/request_pledge.js";
import { RuneEnhancement } from "./actions/rune_enhancement.js";
import { RuneSummon } from "./actions/rune_summon.js";
import { Stake } from "./actions/stake.js";
import { SweepAdventureBoss } from "./actions/sweep_adventure_boss.js";
import { Synthesize } from "./actions/synthesize.js";
import { TransferAsset } from "./actions/transfer_asset.js";
import { TransferAssets } from "./actions/transfer_assets.js";
import { UndelegateValidator } from "./actions/undelegate_validator.js";
import { UnloadFromMyGarages } from "./actions/unload_from_my_garages.js";
import { UnlockCombinationSlot } from "./actions/unlock_combination_slot.js";
import { UnlockEquipmentRecipe } from "./actions/unlock_equipment_recipe.js";
import { UnlockFloor } from "./actions/unlock_floor.js";
import { UnlockRuneSlot } from "./actions/unlock_rune_slot.js";
import { UnlockWorld } from "./actions/unlock_world.js";
import { Wanted } from "./actions/wanted.js";
import {
  ActionDecodeError,
  bytesEqual,
  expectRecord,
  expectText,
  fail,
} from "./decoding.js";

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
  // guild
  delegate_validator: DelegateValidator.decode,
  undelegate_validator: UndelegateValidator.decode,
  make_guild: MakeGuild.decode,
  join_guild: JoinGuild.decode,
  move_guild: MoveGuild.decode,
  quit_guild: QuitGuild.decode,
  request_pledge: RequestPledge.decode,
  end_pledge: EndPledge.decode,
  approve_pledge: ApprovePledge.decode,
  // garage
  load_into_my_garages: LoadIntoMyGarages.decode,
  unload_from_my_garages: UnloadFromMyGarages.decode,
  deliver_to_others_garages: DeliverToOtherGarages.decode,
  stake3: Stake.decode,
  burn_asset: BurnAsset.decode,
  issue_token: IssueToken.decode,
  // battle
  hack_and_slash22: HackAndSlash.decode,
  hack_and_slash_sweep10: HackAndSlashSweep.decode,
  battle_arena15: BattleArena.decode,
  join_arena4: JoinArena.decode,
  raid7: Raid.decode,
  event_dungeon_battle6: EventDungeonBattle.decode,
  // market
  register_product3: RegisterProduct.decode,
  buy_product3: BuyProduct.decode,
  cancel_product_registration2: CancelProductRegistration.decode,
  re_register_product2: ReRegisterProduct.decode,
  // craft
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
  // advboss
  wanted: Wanted.decode,
  unlock_floor: UnlockFloor.decode,
  explore_adventure_boss: ExploreAdventureBoss.decode,
  sweep_adventure_boss: SweepAdventureBoss.decode,
  claim_adventure_boss_reward: ClaimAdventureBossReward.decode,
  // growth
  runeEnhancement2: RuneEnhancement.decode,
  unlock_rune_slot: UnlockRuneSlot.decode,
  aura_summon: AuraSummon.decode,
  rune_summon: RuneSummon.decode,
  costume_summon: CostumeSummon.decode,
  synthesize: Synthesize.decode,
  pet_enhancement: PetEnhancement.decode,
  // claims
  claim_gifts: ClaimGifts.decode,
  claim_patrol_reward: ClaimPatrolReward.decode,
  claim_reward: ClaimReward.decode,
  claim_unbonded: ClaimUnbonded.decode,
  redeem_code3: RedeemCode.decode,
  claim_items: ClaimItems.decode,
  // arena
  battle: Battle.decode,
  infinite_tower_battle: InfiniteTowerBattle.decode,
  hack_and_slash_random_buff: HackAndSlashRandomBuff.decode,
  claim_world_boss_reward: ClaimWorldBossReward.decode,
  claim_raid_reward: ClaimRaidReward.decode,
  event_dungeon_battle_sweep: EventDungeonBattleSweep.decode,
  // unlock
  custom_equipment_craft: CustomEquipmentCraft.decode,
  event_consumable_item_crafts2: EventConsumableItemCrafts.decode,
  event_material_item_crafts2: EventMaterialItemCrafts.decode,
  unlock_equipment_recipe2: UnlockEquipmentRecipe.decode,
  activate_collection: ActivateCollection.decode,
  unlock_world2: UnlockWorld.decode,
  unlock_combination_slot: UnlockCombinationSlot.decode,
};

/** type_ids `decodeAction` understands. */
export const decodableTypeIds = (): readonly string[] => Object.keys(DECODERS);

/**
 * Decode a polymorphic action (`{type_id, values}`) into its action class.
 *
 * Strict: the decoded action must re-encode to exactly the input, so an
 * unknown key, an extra list element or a non-canonical value is refused even
 * where lib9c itself would ignore it.
 *
 * Pass the action **bytes** whenever you have them. They are then compared
 * byte for byte with the re-encoded action, which also refuses encodings a
 * Bencodex value cannot show: a UTF-8 BOM in a text (`\uFEFF` stripped on
 * decode), integers or lengths with leading zeros (`i0200e`, `u005:hello`)
 * and malformed UTF-8. A `Value` input is only compared as a value, so it
 * cannot guarantee that the bytes it came from (and that are signed) were
 * canonical: callers must pass the action bytes, or decode with a strict
 * Bencodex decoder that rejects non-canonical input.
 *
 * Every refusal is an `ActionDecodeError`, including malformed Bencodex.
 * @throws ActionDecodeError
 */
export function decodeAction(input: Uint8Array | Value): PolymorphicAction {
  return decodeActionWith(DECODERS, input);
}

/**
 * `decodeAction` over a given decoder table. Exported for tests only (to
 * check the re-encoding guard against a deliberately lax decoder); not part
 * of the public API.
 * @internal
 */
export function decodeActionWith(
  decoders: Readonly<Record<string, ActionValuesDecoder>>,
  input: Uint8Array | Value,
): PolymorphicAction {
  const bytes = input instanceof Uint8Array ? input : null;
  let value: Value;
  if (bytes) {
    try {
      value = decode(bytes, { onInvalidKeyOrder: "error" });
    } catch (e) {
      fail(`action: not valid Bencodex (${describe(e)})`, e);
    }
  } else {
    value = input as Value;
  }
  const record = expectRecord(value, ["type_id", "values"], "action");
  const typeId = expectText(record.get("type_id"), "action.type_id");
  const decoder = Object.prototype.hasOwnProperty.call(decoders, typeId)
    ? decoders[typeId]
    : undefined;
  if (!decoder) fail(`unsupported type_id ${JSON.stringify(typeId)}`);
  let action: PolymorphicAction;
  let reencoded: Value;
  try {
    action = decoder(record.get("values") as Value);
    reencoded = action.bencode();
  } catch (e) {
    if (e instanceof ActionDecodeError) throw e;
    fail(`${typeId}: ${describe(e)}`, e);
  }
  const canonical = bytes
    ? bytesEqual(encode(reencoded), bytes)
    : areValuesEqual(reencoded, value);
  if (!canonical) fail(`${typeId}: not in the canonical form`);
  return action;
}

const describe = (e: unknown): string =>
  e instanceof Error ? e.message : String(e);
