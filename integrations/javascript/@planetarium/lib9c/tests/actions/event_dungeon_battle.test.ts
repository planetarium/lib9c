import {
  BencodexDictionary,
  type Value,
  areValuesEqual,
} from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  EventDungeonBattle,
  type EventDungeonBattleArgs,
  RuneSlotInfo,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  at,
  expectRejected,
  roundTrip,
  strictDecodingTests,
  tamper,
} from "./strict_decode.js";

const base: EventDungeonBattleArgs = {
  id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
  avatarAddress,
  eventScheduleId: 1001n,
  eventDungeonId: 10010001n,
  eventDungeonStageId: 10010001n,
  equipments: [
    uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
    uuidToGuidBytes("0bbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
  ],
  costumes: [
    uuidToGuidBytes("ffffffff-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
    uuidToGuidBytes("0aaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
  ],
  foods: [
    uuidToGuidBytes("cccccccc-cccc-cccc-cccc-cccccccccccc"),
    uuidToGuidBytes("cccccccc-cccc-0ccc-cccc-cccccccccccc"),
  ],
  buyTicketIfNeeded: false,
  runeInfos: [new RuneSlotInfo(2n, 20001n), new RuneSlotInfo(0n, 10001n)],
};

const cases: EventDungeonBattle[] = [
  new EventDungeonBattle(base),
  new EventDungeonBattle({ ...base, buyTicketIfNeeded: true }),
  new EventDungeonBattle({
    ...base,
    equipments: [],
    costumes: [],
    foods: [],
    runeInfos: [],
  }),
];

describe("EventDungeonBattle", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  describe("round-trip", () => {
    test.each(cases.map((c, i) => [i, c]))("case %i", (_i, action) => {
      const d = roundTrip(action);
      expect(d.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(d.eventScheduleId).toBe(action.eventScheduleId);
      expect(d.eventDungeonId).toBe(action.eventDungeonId);
      expect(d.eventDungeonStageId).toBe(action.eventDungeonStageId);
      expect(d.buyTicketIfNeeded).toBe(action.buyTicketIfNeeded);
      expect(d.foods.length).toBe(action.foods.length);
      expect([...d.id]).toEqual([...action.id]);
    });
    test("serializes lists in lib9c order (sorted)", () => {
      const reversed = new EventDungeonBattle({
        ...base,
        equipments: [...base.equipments].reverse(),
        costumes: [...base.costumes].reverse(),
        foods: [...base.foods].reverse(),
        runeInfos: [...base.runeInfos].reverse(),
      });
      expect(areValuesEqual(reversed.bencode(), cases[0].bencode())).toBe(true);
    });
  });

  describe("strict decoding", () => {
    strictDecodingTests(cases[1], {
      keys: ["l"],
      intText: [
        ["l", 1],
        ["l", 2],
        ["l", 3],
      ],
      address: [["l", 0]],
      sortedGuidLists: [
        ["l", 4],
        ["l", 5],
        ["l", 6],
      ],
      runeLists: [["l", 8]],
      boolean: [["l", 7]],
    });

    const sample = cases[1];
    const l = at(sample.bencode(), ["values", "l"]) as Value[];
    test("l must have exactly 9 elements (lib9c ignores extras)", () => {
      expectRejected(tamper(sample, ["l"], [...l, true]));
      expectRejected(tamper(sample, ["l"], [...l, null]));
      expectRejected(tamper(sample, ["l"], l.slice(0, 8)));
      expectRejected(tamper(sample, ["l"], []));
    });
    test("l must be a list", () => {
      expectRejected(tamper(sample, ["l"], new BencodexDictionary()));
      expectRejected(tamper(sample, ["l"], null));
    });
    test("swapped positions are refused", () => {
      const s2 = [...l];
      [s2[7], s2[8]] = [s2[8], s2[7]];
      expectRejected(tamper(sample, ["l"], s2));
      const s3 = [...l];
      [s3[0], s3[1]] = [s3[1], s3[0]];
      expectRejected(tamper(sample, ["l"], s3));
    });
  });
});
