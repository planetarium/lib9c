import { Buffer } from "buffer";
import { describe, expect, test } from "vitest";
import {
  ExploreAdventureBoss,
  RuneSlotInfo,
  uuidToGuidBytes,
} from "../../src/index.js";
import {
  decodeHex,
  expectRefused,
  refuseAddressTampering,
  refuseGuidListTampering,
  refuseIdTampering,
  refuseRuneListTampering,
  refuseSeasonTampering,
  roundTrip,
  valuesOf,
  withKey,
  withoutKey,
} from "./adventure_boss_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
// In .NET Guid order: g1 < gA < gB.
const g1 = uuidToGuidBytes("0a000000-0000-0000-0000-000000000001");
const gA = uuidToGuidBytes("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
const gB = uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
// .NET compares `_a` as a uint (little-endian bytes 0-3): 0x000000ff <
// 0x01000000, although their first bytes (0xff vs 0x00) say the opposite.
const gLow = uuidToGuidBytes("000000ff-0000-0000-0000-000000000000");
const gHigh = uuidToGuidBytes("01000000-0000-0000-0000-000000000000");

const full = new ExploreAdventureBoss({
  id,
  season: 3n,
  avatarAddress,
  costumes: [gB, g1, gA],
  equipments: [gB],
  foods: [gA, g1],
  runeInfos: [new RuneSlotInfo(3n, 30001n), new RuneSlotInfo(1n, 10001n)],
  stageBuffId: 7n,
});

const cases = [
  full,
  new ExploreAdventureBoss({
    id,
    season: 3n,
    avatarAddress,
    costumes: [],
    equipments: [],
    foods: [],
    runeInfos: [],
  }),
  new ExploreAdventureBoss({
    id,
    season: 1n,
    avatarAddress,
    costumes: [gHigh, gLow],
    equipments: [gA, gB],
    foods: [],
    runeInfos: [new RuneSlotInfo(0n, 10001n)],
    stageBuffId: null,
  }),
];

/** `buildExploreAdventureBossPlainValue` in the web game (same as `full`). */
const GAME_HEX =
  "6475373a747970655f69647532323a6578706c6f72655f616476656e747572655f626f737375363a76616c756573647531333a6176617461724164647265737332303ade3873db166647cc3538ef64eaa8a0ccfd51b9fe75383a636f7374756d65736c31363a0000000a00000000000000000000000131363aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa31363abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb657531303a65717569706d656e74736c31363abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb6575353a666f6f64736c31363a0000000a00000000000000000000000131363aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa6575323a696431363a5e5a19ae3fb46d4c8fd39f38311a45eb75313a726c6c75313a3175353a3130303031656c75313a3375353a3330303031656575363a736561736f6e6933657531313a737461676542756666496475313a376565";
/** Same, with no equipment and no stage buff. */
const GAME_HEX_EMPTY =
  "6475373a747970655f69647532323a6578706c6f72655f616476656e747572655f626f737375363a76616c756573647531333a6176617461724164647265737332303ade3873db166647cc3538ef64eaa8a0ccfd51b9fe75383a636f7374756d65736c657531303a65717569706d656e74736c6575353a666f6f64736c6575323a696431363a5e5a19ae3fb46d4c8fd39f38311a45eb75313a726c6575363a736561736f6e6933656565";

const hex = (b: Uint8Array) => Buffer.from(b).toString("hex");

describe("ExploreAdventureBoss", () => {
  runTests("C# reads", cases);

  test("round trip", () => {
    for (const action of cases) {
      const decoded = roundTrip(action, ExploreAdventureBoss);
      expect(decoded.season).toBe(action.season);
      expect(decoded.stageBuffId).toBe(action.stageBuffId);
      expect(decoded.costumes.length).toBe(action.costumes.length);
      expect(decoded.foods.length).toBe(action.foods.length);
      expect(decoded.runeInfos.length).toBe(action.runeInfos.length);
    }
  });

  test("serializes lists in lib9c order", () => {
    const decoded = roundTrip(full, ExploreAdventureBoss);
    expect(decoded.costumes.map(hex)).toEqual([g1, gA, gB].map(hex));
    expect(decoded.foods.map(hex)).toEqual([g1, gA].map(hex));
    expect(decoded.runeInfos.map((r) => r.slotIndex)).toEqual([1n, 3n]);
    const byA = roundTrip(cases[2], ExploreAdventureBoss);
    expect(byA.costumes.map(hex)).toEqual([gLow, gHigh].map(hex));
  });

  test("decodes the web game's bytes", () => {
    const decoded = decodeHex(GAME_HEX, ExploreAdventureBoss);
    expect(decoded.season).toBe(3n);
    expect(decoded.stageBuffId).toBe(7n);
    expect(decoded.serialize()).toEqual(full.serialize());
    const empty = decodeHex(GAME_HEX_EMPTY, ExploreAdventureBoss);
    expect(empty.stageBuffId).toBe(null);
    expect(empty.equipments).toEqual([]);
  });

  test("refuses tampered values", () => {
    const t = "explore_adventure_boss";
    const v = valuesOf(full);
    expectRefused(t, withKey(v, "x", "fake"));
    expectRefused(t, withKey(v, "s", 3n));
    expectRefused(t, withoutKey(v, "r"));
    refuseIdTampering(t, v);
    refuseAddressTampering(t, v, "avatarAddress");
    refuseSeasonTampering(t, v, "season");
    for (const key of ["costumes", "equipments", "foods"]) {
      expectRefused(t, withoutKey(v, key));
      refuseGuidListTampering(t, v, key, [g1, gA]);
    }
    refuseRuneListTampering(t, v);
    // stageBuffId: int Text only, canonical, never Null or Integer.
    expectRefused(t, withKey(v, "stageBuffId", null));
    expectRefused(t, withKey(v, "stageBuffId", 7n));
    for (const s of [" 7", "07", "+7", "", "2147483648"]) {
      expectRefused(t, withKey(v, "stageBuffId", s));
    }
  });
});
