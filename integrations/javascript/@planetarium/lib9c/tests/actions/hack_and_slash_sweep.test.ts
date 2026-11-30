import { areValuesEqual } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  HackAndSlashSweep,
  type HackAndSlashSweepArgs,
  RuneSlotInfo,
  decodeAction,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  REMOVE,
  edit,
  expectRejected,
  roundTrip,
  strictDecodingTests,
  tamper,
} from "./strict_decode.js";

const base: HackAndSlashSweepArgs = {
  id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
  avatarAddress,
  worldId: 1n,
  stageId: 5n,
  apStoneCount: 0n,
  actionPoint: 120n,
  costumes: [
    uuidToGuidBytes("ffffffff-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
    uuidToGuidBytes("0aaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
  ],
  equipments: [
    uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
    uuidToGuidBytes("bbbbbbbb-0bbb-bbbb-bbbb-bbbbbbbbbbbb"),
  ],
  runeInfos: [new RuneSlotInfo(2n, 20001n), new RuneSlotInfo(0n, 10001n)],
};

const cases: HackAndSlashSweep[] = [
  new HackAndSlashSweep(base),
  new HackAndSlashSweep({
    ...base,
    apStoneCount: 100n,
    actionPoint: 0n,
    entryCostItemId: 600201n,
    entryCostItemCount: 120n,
  }),
  new HackAndSlashSweep({
    ...base,
    costumes: [],
    equipments: [],
    runeInfos: [],
  }),
];

describe("HackAndSlashSweep", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  describe("round-trip", () => {
    test.each(cases.map((c, i) => [i, c]))("case %i", (_i, action) => {
      const d = roundTrip(action);
      expect(d.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(d.worldId).toBe(action.worldId);
      expect(d.stageId).toBe(action.stageId);
      expect(d.apStoneCount).toBe(action.apStoneCount);
      expect(d.actionPoint).toBe(action.actionPoint);
      expect(d.entryCostItemId).toBe(action.entryCostItemId);
      expect(d.entryCostItemCount).toBe(action.entryCostItemCount);
      expect(d.equipments.length).toBe(action.equipments.length);
      expect([...d.id]).toEqual([...action.id]);
    });
    test("serializes lists in lib9c order (sorted)", () => {
      const reversed = new HackAndSlashSweep({
        ...base,
        costumes: [...base.costumes].reverse(),
        equipments: [...base.equipments].reverse(),
        runeInfos: [...base.runeInfos].reverse(),
      });
      expect(areValuesEqual(reversed.bencode(), cases[0].bencode())).toBe(true);
    });
  });

  describe("strict decoding", () => {
    strictDecodingTests(cases[1], {
      keys: [
        "avatarAddress",
        "worldId",
        "stageId",
        "costumes",
        "equipments",
        "runeInfos",
        "apStoneCount",
        "actionPoint",
      ],
      intText: [["worldId"], ["stageId"], ["apStoneCount"], ["actionPoint"]],
      address: [["avatarAddress"]],
      sortedGuidLists: [["costumes"], ["equipments"]],
      runeLists: [["runeInfos"]],
    });

    const sample = cases[1];
    test("entry cost keys come together", () => {
      expectRejected(tamper(sample, ["entryCostItemId"], REMOVE));
      expectRejected(tamper(sample, ["entryCostItemCount"], REMOVE));
      expectRejected(tamper(cases[0], ["entryCostItemId"], 600201n));
      expectRejected(tamper(cases[0], ["entryCostItemCount"], 15n));
      const neither = edit(
        tamper(sample, ["entryCostItemId"], REMOVE),
        ["values", "entryCostItemCount"],
        REMOVE,
      );
      expect(areValuesEqual(decodeAction(neither).bencode(), neither)).toBe(
        true,
      );
    });
    test("entry cost must be a positive int32 Integer", () => {
      for (const key of ["entryCostItemId", "entryCostItemCount"]) {
        for (const bad of [0n, -1n, 2147483648n, "120", null]) {
          expectRejected(tamper(sample, [key], bad));
        }
      }
    });
    test("negative counts are refused", () => {
      expectRejected(tamper(sample, ["apStoneCount"], "-1"));
      expectRejected(tamper(sample, ["actionPoint"], "-1"));
    });
  });
});
