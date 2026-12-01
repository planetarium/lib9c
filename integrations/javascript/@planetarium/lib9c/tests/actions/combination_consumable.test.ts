import { describe, expect, test } from "vitest";
import { CombinationConsumable, uuidToGuidBytes } from "../../src/index.js";
import { runTests } from "./common.js";
import {
  NON_CANONICAL_INT_TEXTS,
  expectRefused,
  expectRoundTrip,
  valuesOf,
  withKey,
  withoutKey,
} from "./craft_helpers.js";
import { avatarAddress } from "./fixtures.js";

const cases = [
  new CombinationConsumable({
    id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
    avatarAddress,
    slotIndex: 0,
    recipeId: 1,
  }),
  new CombinationConsumable({
    id: uuidToGuidBytes("97b69171-6482-4e11-b2c9-1c671615321b"),
    avatarAddress,
    slotIndex: 7,
    recipeId: 2147483647,
  }),
];

describe("CombinationConsumable", () => {
  runTests("valid case", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c]))("round-trips case %i", (_i, c) => {
      const decoded = expectRoundTrip(c, CombinationConsumable);
      expect(decoded.avatarAddress.toHex()).toBe(c.avatarAddress.toHex());
      expect(decoded.slotIndex).toBe(c.slotIndex);
      expect(decoded.recipeId).toBe(c.recipeId);
    });

    const base = valuesOf(cases[0]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused(
        "combination_consumable9",
        CombinationConsumable.decode,
        values,
      );

    test("refuses an extra key", () => refuse(withKey(base, "i", null)));
    test.each(["id", "a", "s", "r"])("refuses a missing %s", (k) =>
      refuse(withoutKey(base, k)),
    );
    test.each(["s", "r"])("refuses %s as an integer", (k) =>
      refuse(withKey(base, k, 1n)),
    );
    test.each(
      ["s", "r"].flatMap((k) => NON_CANONICAL_INT_TEXTS.map((t) => [k, t])),
    )("refuses %s = %j", (k, t) => refuse(withKey(base, k, t)));
    test("refuses r beyond int32", () =>
      refuse(withKey(base, "r", "2147483648")));
    test("refuses an address of the wrong length", () =>
      refuse(withKey(base, "a", new Uint8Array(0))));
  });
});
