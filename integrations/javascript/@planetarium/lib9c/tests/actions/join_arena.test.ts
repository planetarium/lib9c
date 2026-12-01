import { areValuesEqual } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  JoinArena,
  type JoinArenaArgs,
  RuneSlotInfo,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import { roundTrip, strictDecodingTests } from "./strict_decode.js";

const base: JoinArenaArgs = {
  id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
  avatarAddress,
  championshipId: 1n,
  round: 1n,
  costumes: [
    uuidToGuidBytes("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
    uuidToGuidBytes("0aaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
  ],
  equipments: [
    uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
    uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-0bbbbbbbbbbb"),
  ],
  runeInfos: [new RuneSlotInfo(1n, 1n), new RuneSlotInfo(0n, 10001n)],
};

const cases: JoinArena[] = [
  new JoinArena(base),
  new JoinArena({ ...base, championshipId: 12n, round: 8n }),
  new JoinArena({ ...base, costumes: [], equipments: [], runeInfos: [] }),
];

describe("JoinArena", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  describe("round-trip", () => {
    test.each(cases.map((c, i) => [i, c]))("case %i", (_i, action) => {
      const d = roundTrip(action);
      expect(d.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(d.championshipId).toBe(action.championshipId);
      expect(d.round).toBe(action.round);
      expect(d.costumes.length).toBe(action.costumes.length);
      expect([...d.id]).toEqual([...action.id]);
    });
    test("serializes lists in lib9c order (sorted)", () => {
      const reversed = new JoinArena({
        ...base,
        costumes: [...base.costumes].reverse(),
        equipments: [...base.equipments].reverse(),
        runeInfos: [...base.runeInfos].reverse(),
      });
      expect(areValuesEqual(reversed.bencode(), cases[0].bencode())).toBe(true);
    });
  });

  describe("strict decoding", () => {
    strictDecodingTests(cases[0], {
      keys: [
        "avatarAddress",
        "championshipId",
        "round",
        "costumes",
        "equipments",
        "runeInfos",
      ],
      intText: [["championshipId"], ["round"]],
      address: [["avatarAddress"]],
      sortedGuidLists: [["costumes"], ["equipments"]],
      runeLists: [["runeInfos"]],
    });
  });
});
