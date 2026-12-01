import { describe, expect, test } from "vitest";
import { CostumeSummon, uuidToGuidBytes } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  expectRefused,
  gameActionRefusals,
  hex,
  int32IntegerRefusals,
  roundTrip,
  valuesOf,
  withKey,
} from "./growth_decode_helpers.js";

const T = "costume_summon";
const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const cases = () => [
  new CostumeSummon({ id, avatarAddress, groupId: 20001, summonCount: 1 }),
  new CostumeSummon({ id, avatarAddress, groupId: 20001, summonCount: 10 }),
  new CostumeSummon({ avatarAddress, groupId: -1, summonCount: 100 }),
  new CostumeSummon({ avatarAddress, groupId: 2147483647, summonCount: 1 }),
];

describe("CostumeSummon", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, CostumeSummon);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.groupId).toBe(action.groupId);
      expect(decoded.summonCount).toBe(action.summonCount);
      expect(hex(decoded.id)).toBe(hex(action.id));
    });

    const base = valuesOf(cases()[1]);
    gameActionRefusals(T, base, "aa");
    int32IntegerRefusals(T, base, "gid");
    int32IntegerRefusals(T, base, "sc");
    test.each([0n, -1n, 2n, 11n, 50n, 1000n, -10n])(
      "refuses summonCount %s",
      (sc) => expectRefused(T, withKey(base, "sc", sc)),
    );
    test("refuses text ints (aura_summon's form)", () => {
      expectRefused(T, withKey(base, "gid", "20001"));
      expectRefused(T, withKey(base, "sc", "10"));
    });
  });
});
