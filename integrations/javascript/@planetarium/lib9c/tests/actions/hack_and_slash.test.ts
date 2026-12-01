import { type Dictionary, areValuesEqual } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  HackAndSlash,
  type HackAndSlashArgs,
  RuneSlotInfo,
  decodeAction,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  REMOVE,
  at,
  edit,
  expectRejected,
  roundTrip,
  strictDecodingTests,
  tamper,
} from "./strict_decode.js";

const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const base: HackAndSlashArgs = {
  id,
  avatarAddress,
  worldId: 1n,
  stageId: 5n,
  stageBuffId: null,
  apStoneCount: 0n,
  totalPlayCount: 1n,
  costumes: [
    uuidToGuidBytes("ffffffff-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
    uuidToGuidBytes("0aaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
  ],
  equipments: [
    uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
    uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-0bbbbbbbbbbb"),
    uuidToGuidBytes("bbbbbbbb-0bbb-bbbb-bbbb-bbbbbbbbbbbb"),
  ],
  foods: [
    uuidToGuidBytes("cccccccc-cccc-cccc-cccc-cccccccccccc"),
    uuidToGuidBytes("8ccccccc-cccc-cccc-cccc-cccccccccccc"),
  ],
  runeInfos: [
    new RuneSlotInfo(3n, 30001n),
    new RuneSlotInfo(1n, 10001n),
    new RuneSlotInfo(2n, 20001n),
  ],
};

const cases: HackAndSlash[] = [
  new HackAndSlash(base),
  new HackAndSlash({
    ...base,
    stageBuffId: 3n,
    totalPlayCount: 3n,
    apStoneCount: 10n,
    entryCostItemId: 600201n,
    entryCostItemCount: 15n,
  }),
  new HackAndSlash({
    ...base,
    costumes: [],
    equipments: [],
    foods: [],
    runeInfos: [],
  }),
  new HackAndSlash({ ...base, stageBuffId: 0n, worldId: 10n, stageId: 451n }),
];

describe("HackAndSlash", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  describe("round-trip", () => {
    test.each(cases.map((c, i) => [i, c]))("case %i", (_i, action) => {
      const d = roundTrip(action);
      expect(d.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(d.worldId).toBe(action.worldId);
      expect(d.stageId).toBe(action.stageId);
      expect(d.stageBuffId).toBe(action.stageBuffId);
      expect(d.totalPlayCount).toBe(action.totalPlayCount);
      expect(d.apStoneCount).toBe(action.apStoneCount);
      expect(d.entryCostItemId).toBe(action.entryCostItemId);
      expect(d.entryCostItemCount).toBe(action.entryCostItemCount);
      expect(d.foods.length).toBe(action.foods.length);
      expect(d.runeInfos.map((r) => r.slotIndex)).toEqual(
        [...action.runeInfos.map((r) => r.slotIndex)].sort(),
      );
      expect([...d.id]).toEqual([...action.id]);
    });

    test("serializes lists in lib9c order (sorted)", () => {
      const v = cases[0].bencode();
      const sorted = new HackAndSlash({
        ...base,
        costumes: [...base.costumes].reverse(),
        equipments: [...base.equipments].reverse(),
        foods: [...base.foods].reverse(),
        runeInfos: [...base.runeInfos].reverse(),
      }).bencode();
      expect(areValuesEqual(v, sorted)).toBe(true);
    });

    test("omits zero entry cost and a null buff, like lib9c", () => {
      const values = at(cases[0].bencode(), ["values"]) as Dictionary;
      expect(values.size).toBe(10);
      expect(values.has("entryCostItemId")).toBe(false);
      expect(values.has("entryCostItemCount")).toBe(false);
      expect(values.has("stageBuffId")).toBe(false);
    });
  });

  describe("strict decoding", () => {
    strictDecodingTests(cases[1], {
      keys: [
        "avatarAddress",
        "worldId",
        "stageId",
        "equipments",
        "costumes",
        "foods",
        "r",
        "totalPlayCount",
        "apStoneCount",
      ],
      intText: [
        ["worldId"],
        ["stageId"],
        ["totalPlayCount"],
        ["apStoneCount"],
        ["stageBuffId"],
      ],
      address: [["avatarAddress"]],
      sortedGuidLists: [["equipments"], ["costumes"], ["foods"]],
      runeLists: [["r"]],
    });

    const sample = cases[1];
    test("entry cost keys come together", () => {
      expectRejected(tamper(sample, ["entryCostItemId"], REMOVE));
      expectRejected(tamper(sample, ["entryCostItemCount"], REMOVE));
      expectRejected(tamper(cases[0], ["entryCostItemId"], 600201n));
      expectRejected(tamper(cases[0], ["entryCostItemCount"], 15n));
    });
    test("optional keys may be absent", () => {
      const noBuff = tamper(sample, ["stageBuffId"], REMOVE);
      const noCost = edit(
        edit(sample.bencode(), ["values", "entryCostItemId"], REMOVE),
        ["values", "entryCostItemCount"],
        REMOVE,
      );
      for (const input of [noBuff, noCost]) {
        const d = decodeAction(input);
        expect(areValuesEqual(d.bencode(), input)).toBe(true);
      }
      expect((decodeAction(noBuff) as HackAndSlash).stageBuffId).toBeNull();
      expect((decodeAction(noCost) as HackAndSlash).entryCostItemId).toBe(0n);
    });
    test("entry cost must be a positive int32 Integer", () => {
      for (const key of ["entryCostItemId", "entryCostItemCount"]) {
        for (const bad of [0n, -1n, 2147483648n, "15", null]) {
          expectRejected(tamper(sample, [key], bad));
        }
      }
      // the largest int32 is fine
      expect(() =>
        roundTrip(
          new HackAndSlash({
            ...base,
            entryCostItemId: 2147483647n,
            entryCostItemCount: 2147483647n,
          }),
        ),
      ).not.toThrow();
    });
    test("stageBuffId: null is refused (lib9c writes no key instead)", () =>
      expectRejected(tamper(sample, ["stageBuffId"], null)));
    test("totalPlayCount must be at least 1", () => {
      expectRejected(tamper(sample, ["totalPlayCount"], "0"));
      expectRejected(tamper(sample, ["totalPlayCount"], "-1"));
    });
    test("apStoneCount must not be negative", () =>
      expectRejected(tamper(sample, ["apStoneCount"], "-1")));
    test("a non-canonical stageBuffId is refused", () =>
      expectRejected(tamper(sample, ["stageBuffId"], "03")));
  });
});
