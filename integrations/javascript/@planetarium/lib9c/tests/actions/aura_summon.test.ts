import { describe, expect, test } from "vitest";
import { AuraSummon, uuidToGuidBytes } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  expectRefused,
  gameActionRefusals,
  hex,
  intTextRefusals,
  roundTrip,
  valuesOf,
  withKey,
} from "./growth_decode_helpers.js";

const T = "aura_summon";
const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const cases = () => [
  new AuraSummon({ id, avatarAddress, groupId: 10001, summonCount: 1 }),
  new AuraSummon({ id, avatarAddress, groupId: 10002, summonCount: 10 }),
  new AuraSummon({ avatarAddress, groupId: 0, summonCount: 100 }),
];

describe("AuraSummon", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, AuraSummon);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.groupId).toBe(action.groupId);
      expect(decoded.summonCount).toBe(action.summonCount);
      expect(hex(decoded.id)).toBe(hex(action.id));
    });

    const base = valuesOf(cases()[1]);
    gameActionRefusals(T, base, "aa");
    intTextRefusals(T, base, "gid");
    intTextRefusals(T, base, "sc");
    test.each(["0", "-1", "2", "11", "50", "1000", "-10"])(
      "refuses summonCount %s",
      (sc) => expectRefused(T, withKey(base, "sc", sc)),
    );
    test("refuses Integer ints (rune_summon's form)", () => {
      expectRefused(T, withKey(base, "gid", 10002n));
      expectRefused(T, withKey(base, "sc", 10n));
    });
  });
});
