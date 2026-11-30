import { describe, expect, test } from "vitest";
import { decodableTypeIds } from "../../src/index.js";

/**
 * Every type_id the signing bridge must be able to show, exactly. A decoder
 * added or removed without updating this list fails here.
 */
const EXPECTED_TYPE_IDS: readonly string[] = [
  "activate_collection",
  "approve_pledge",
  "aura_summon",
  "battle",
  "battle_arena15",
  "burn_asset",
  "buy_product3",
  "cancel_product_registration2",
  "charge_action_point3",
  "claim_adventure_boss_reward",
  "claim_gifts",
  "claim_items",
  "claim_patrol_reward",
  "claim_raid_reward",
  "claim_reward",
  "claim_stake_reward9",
  "claim_unbonded",
  "claim_world_boss_reward",
  "combination_consumable9",
  "combination_equipment17",
  "costume_summon",
  "create_avatar11",
  "custom_equipment_craft",
  "daily_reward7",
  "delegate_validator",
  "deliver_to_others_garages",
  "end_pledge",
  "event_consumable_item_crafts2",
  "event_dungeon_battle_sweep",
  "event_dungeon_battle6",
  "event_material_item_crafts2",
  "explore_adventure_boss",
  "grinding2",
  "hack_and_slash_random_buff",
  "hack_and_slash_sweep10",
  "hack_and_slash22",
  "infinite_tower_battle",
  "issue_token",
  "item_enhancement14",
  "join_arena4",
  "join_guild",
  "load_into_my_garages",
  "make_guild",
  "move_guild",
  "pet_enhancement",
  "quit_guild",
  "raid7",
  "rapid_combination10",
  "re_register_product2",
  "redeem_code3",
  "register_product3",
  "request_pledge",
  "rune_summon",
  "runeEnhancement2",
  "stake3",
  "sweep_adventure_boss",
  "synthesize",
  "transfer_asset5",
  "transfer_assets3",
  "undelegate_validator",
  "unload_from_my_garages",
  "unlock_combination_slot",
  "unlock_equipment_recipe2",
  "unlock_floor",
  "unlock_rune_slot",
  "unlock_world2",
  "wanted",
];

describe("decodableTypeIds", () => {
  test("has no type_id twice", () => {
    const ids = decodableTypeIds();
    expect(new Set(ids).size).toBe(ids.length);
    expect(new Set(EXPECTED_TYPE_IDS).size).toBe(EXPECTED_TYPE_IDS.length);
  });

  test("is exactly the expected list", () => {
    const actual = [...decodableTypeIds()].sort();
    const expected = [...EXPECTED_TYPE_IDS].sort();
    expect({
      missing: expected.filter((id) => !actual.includes(id)),
      unexpected: actual.filter((id) => !expected.includes(id)),
    }).toEqual({ missing: [], unexpected: [] });
    expect(actual).toEqual(expected);
    expect(actual.length).toBe(67);
  });
});
