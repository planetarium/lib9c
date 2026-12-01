import { Buffer } from "buffer";
import { describe, expect, test } from "vitest";
import {
  RuneSlotInfo,
  SweepAdventureBoss,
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

const full = new SweepAdventureBoss({
  id,
  season: 3n,
  avatarAddress,
  costumes: [gB, g1, gA],
  equipments: [g1, gB],
  runeInfos: [new RuneSlotInfo(3n, 30001n), new RuneSlotInfo(1n, 10001n)],
});

const cases = [
  full,
  new SweepAdventureBoss({
    id,
    season: 3n,
    avatarAddress,
    costumes: [],
    equipments: [],
    runeInfos: [],
  }),
  new SweepAdventureBoss({
    id,
    season: -1n,
    avatarAddress,
    costumes: [],
    equipments: [gA],
    runeInfos: [new RuneSlotInfo(-1n, 2147483647n)],
  }),
];

/** `buildSweepAdventureBossPlainValue` in the web game (same as `full`). */
const GAME_HEX =
  "6475373a747970655f69647532303a73776565705f616476656e747572655f626f737375363a76616c7565736475313a6132303ade3873db166647cc3538ef64eaa8a0ccfd51b9fe75313a636c31363a0000000a00000000000000000000000131363aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa31363abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb6575313a656c31363a0000000a00000000000000000000000131363abbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb6575323a696431363a5e5a19ae3fb46d4c8fd39f38311a45eb75313a726c6c75313a3175353a3130303031656c75313a3375353a3330303031656575313a736933656565";

const hex = (b: Uint8Array) => Buffer.from(b).toString("hex");

describe("SweepAdventureBoss", () => {
  runTests("C# reads", cases);

  test("round trip", () => {
    for (const action of cases) {
      const decoded = roundTrip(action, SweepAdventureBoss);
      expect(decoded.season).toBe(action.season);
      expect(decoded.costumes.length).toBe(action.costumes.length);
      expect(decoded.equipments.length).toBe(action.equipments.length);
      expect(decoded.runeInfos.length).toBe(action.runeInfos.length);
    }
    const decoded = roundTrip(full, SweepAdventureBoss);
    expect(decoded.costumes.map(hex)).toEqual([g1, gA, gB].map(hex));
    expect(decoded.runeInfos.map((r) => r.runeId)).toEqual([10001n, 30001n]);
  });

  test("decodes the web game's bytes", () => {
    const decoded = decodeHex(GAME_HEX, SweepAdventureBoss);
    expect(decoded.season).toBe(3n);
    expect(decoded.serialize()).toEqual(full.serialize());
  });

  test("refuses tampered values", () => {
    const t = "sweep_adventure_boss";
    const v = valuesOf(full);
    expectRefused(t, withKey(v, "x", "fake"));
    expectRefused(t, withKey(v, "foods", []));
    expectRefused(t, withKey(v, "season", 3n));
    expectRefused(t, withoutKey(v, "r"));
    refuseIdTampering(t, v);
    refuseAddressTampering(t, v, "a");
    refuseSeasonTampering(t, v, "s");
    for (const key of ["c", "e"]) {
      expectRefused(t, withoutKey(v, key));
      refuseGuidListTampering(t, v, key, [g1, gA]);
    }
    refuseRuneListTampering(t, v);
  });
});
