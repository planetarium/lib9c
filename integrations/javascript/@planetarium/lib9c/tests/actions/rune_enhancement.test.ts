import { describe, expect, test } from "vitest";
import { RuneEnhancement, uuidToGuidBytes } from "../../src/index.js";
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

const T = "runeEnhancement2";
const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const cases = () => [
  new RuneEnhancement({ id, avatarAddress, runeId: 10001 }),
  new RuneEnhancement({ id, avatarAddress, runeId: 30001, tryCount: 100 }),
  new RuneEnhancement({ id, avatarAddress, runeId: 0, tryCount: 2147483647 }),
  new RuneEnhancement({ avatarAddress, runeId: -1, tryCount: 1 }),
];

describe("RuneEnhancement", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, RuneEnhancement);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.runeId).toBe(action.runeId);
      expect(decoded.tryCount).toBe(action.tryCount);
      expect(hex(decoded.id)).toBe(hex(action.id));
    });

    test("tryCount defaults to 1", () =>
      expect(new RuneEnhancement({ avatarAddress, runeId: 1 }).tryCount).toBe(
        1,
      ));

    const base = valuesOf(cases()[1]);
    gameActionRefusals(T, base, "a");
    intTextRefusals(T, base, "r");
    intTextRefusals(T, base, "t");
    test.each(["0", "-1", "-2147483648"])("refuses tryCount %s", (t) =>
      expectRefused(T, withKey(base, "t", t)),
    );
  });
});
