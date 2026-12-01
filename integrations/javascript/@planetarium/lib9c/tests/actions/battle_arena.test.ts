import { Address } from "@planetarium/account";
import { areValuesEqual } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  BattleArena,
  type BattleArenaArgs,
  RuneSlotInfo,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  expectRejected,
  roundTrip,
  strictDecodingTests,
  tamper,
} from "./strict_decode.js";

const enemyAvatarAddress = Address.fromHex(
  "0x2cBaDf26574756119cF705289C33710F27443767",
);
const base: BattleArenaArgs = {
  id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
  myAvatarAddress: avatarAddress,
  enemyAvatarAddress,
  championshipId: 1n,
  round: 2n,
  ticket: 1n,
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

const cases: BattleArena[] = [
  new BattleArena(base),
  new BattleArena({ ...base, ticket: 8n, championshipId: 0n, round: 1n }),
  new BattleArena({ ...base, costumes: [], equipments: [], runeInfos: [] }),
];

describe("BattleArena", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  describe("round-trip", () => {
    test.each(cases.map((c, i) => [i, c]))("case %i", (_i, action) => {
      const d = roundTrip(action);
      expect(d.myAvatarAddress.equals(action.myAvatarAddress)).toBe(true);
      expect(d.enemyAvatarAddress.equals(action.enemyAvatarAddress)).toBe(true);
      expect(d.championshipId).toBe(action.championshipId);
      expect(d.round).toBe(action.round);
      expect(d.ticket).toBe(action.ticket);
      expect([...d.id]).toEqual([...action.id]);
    });
    test("serializes lists in lib9c order (sorted)", () => {
      const reversed = new BattleArena({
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
      keys: ["maa", "eaa", "chi", "rd", "tk", "cs", "es", "ri"],
      intText: [["chi"], ["rd"], ["tk"]],
      address: [["maa"], ["eaa"]],
      sortedGuidLists: [["cs"], ["es"]],
      runeLists: [["ri"]],
    });
    test("a ticket count below 1 is refused (lib9c refuses it on read)", () => {
      expectRejected(tamper(cases[0], ["tk"], "0"));
      expectRejected(tamper(cases[0], ["tk"], "-1"));
    });
  });
});
