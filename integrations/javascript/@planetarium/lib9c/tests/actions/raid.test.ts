import { describe, expect, test } from "vitest";
import {
  Raid,
  type RaidArgs,
  RuneSlotInfo,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import { roundTrip, strictDecodingTests } from "./strict_decode.js";

// Deliberately not sorted: raid7 keeps the item lists in the given order.
const base: RaidArgs = {
  id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
  avatarAddress,
  equipmentIds: [
    uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
    uuidToGuidBytes("0bbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
    uuidToGuidBytes("fbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
  ],
  costumeIds: [
    uuidToGuidBytes("ffffffff-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
    uuidToGuidBytes("0aaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
  ],
  foodIds: [
    uuidToGuidBytes("cccccccc-cccc-cccc-cccc-cccccccccccc"),
    uuidToGuidBytes("0ccccccc-cccc-cccc-cccc-cccccccccccc"),
  ],
  runeInfos: [new RuneSlotInfo(2n, 20001n), new RuneSlotInfo(0n, 10001n)],
  payNcg: false,
};

const cases: Raid[] = [
  new Raid(base),
  new Raid({ ...base, payNcg: true }),
  new Raid({
    ...base,
    equipmentIds: [],
    costumeIds: [],
    foodIds: [],
    runeInfos: [],
  }),
];

describe("Raid", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  describe("round-trip", () => {
    test.each(cases.map((c, i) => [i, c]))("case %i", (_i, action) => {
      const d = roundTrip(action);
      expect(d.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(d.payNcg).toBe(action.payNcg);
      // order preserved
      expect(d.equipmentIds.map((g) => [...g])).toEqual(
        action.equipmentIds.map((g) => [...g]),
      );
      expect(d.foodIds.map((g) => [...g])).toEqual(
        action.foodIds.map((g) => [...g]),
      );
      expect(d.runeInfos.map((r) => r.slotIndex)).toEqual(
        [...action.runeInfos.map((r) => r.slotIndex)].sort(),
      );
      expect([...d.id]).toEqual([...action.id]);
    });
  });

  describe("strict decoding", () => {
    strictDecodingTests(cases[1], {
      keys: ["a", "e", "c", "f", "r", "p"],
      address: [["a"]],
      unsortedGuidLists: [["e"], ["c"], ["f"]],
      runeLists: [["r"]],
      boolean: [["p"]],
    });
  });
});
