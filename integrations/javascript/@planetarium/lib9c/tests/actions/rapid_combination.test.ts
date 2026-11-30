import { describe, expect, test } from "vitest";
import { RapidCombination, uuidToGuidBytes } from "../../src/index.js";
import { runTests } from "./common.js";
import {
  expectRefused,
  expectRoundTrip,
  valuesOf,
  withKey,
  withoutKey,
} from "./craft_helpers.js";
import { avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");

const cases = [
  new RapidCombination({ id, avatarAddress, slotIndexList: [0] }),
  new RapidCombination({ id, avatarAddress, slotIndexList: [0, 2, 3] }),
  new RapidCombination({ id, avatarAddress, slotIndexList: [] }),
];

describe("RapidCombination", () => {
  runTests("valid case", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c]))("round-trips case %i", (_i, c) => {
      const decoded = expectRoundTrip(c, RapidCombination);
      expect(decoded.avatarAddress.toHex()).toBe(c.avatarAddress.toHex());
      expect(decoded.slotIndexList).toEqual(c.slotIndexList);
    });

    const base = valuesOf(cases[1]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused("rapid_combination10", RapidCombination.decode, values);

    test("refuses an extra key", () => refuse(withKey(base, "x", [])));
    test.each(["id", "a", "s"])("refuses a missing %s", (k) =>
      refuse(withoutKey(base, k)),
    );
    test("refuses slots as text (they are integers)", () =>
      refuse(withKey(base, "s", ["0", "2"])));
    test("refuses s as a single integer", () => refuse(withKey(base, "s", 0n)));
    test("refuses a repeated slot", () =>
      refuse(withKey(base, "s", [0n, 2n, 0n])));
    test.each([2147483648n, -2147483649n])("refuses slot %s", (n) =>
      refuse(withKey(base, "s", [n])),
    );
    test("refuses a nested list", () => refuse(withKey(base, "s", [[0n]])));
    test("refuses an address of the wrong length", () =>
      refuse(withKey(base, "a", new Uint8Array(21))));
  });
});
