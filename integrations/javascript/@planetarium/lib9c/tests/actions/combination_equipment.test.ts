import { describe, expect, test } from "vitest";
import { CombinationEquipment, uuidToGuidBytes } from "../../src/index.js";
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

const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");

const cases = [
  new CombinationEquipment({
    id,
    avatarAddress,
    slotIndex: 0,
    recipeId: 1,
    subRecipeId: null,
    payByCrystal: false,
    useHammerPoint: false,
    petId: null,
  }),
  new CombinationEquipment({
    id,
    avatarAddress,
    slotIndex: 3,
    recipeId: 152,
    subRecipeId: 304,
    payByCrystal: true,
    useHammerPoint: true,
    petId: 1001,
  }),
];

describe("CombinationEquipment", () => {
  runTests("valid case", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c]))("round-trips case %i", (_i, c) => {
      const decoded = expectRoundTrip(c, CombinationEquipment);
      expect(decoded.avatarAddress.toHex()).toBe(c.avatarAddress.toHex());
      expect(decoded.slotIndex).toBe(c.slotIndex);
      expect(decoded.recipeId).toBe(c.recipeId);
      expect(decoded.subRecipeId).toBe(c.subRecipeId);
      expect(decoded.payByCrystal).toBe(c.payByCrystal);
      expect(decoded.useHammerPoint).toBe(c.useHammerPoint);
      expect(decoded.petId).toBe(c.petId);
    });

    const base = valuesOf(cases[1]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused(
        "combination_equipment17",
        CombinationEquipment.decode,
        values,
      );

    test("refuses an extra key", () => refuse(withKey(base, "x", null)));
    test.each(["id", "a", "s", "r", "i", "p", "h", "pid"])(
      "refuses a missing %s",
      (k) => refuse(withoutKey(base, k)),
    );
    test.each(["s", "r", "i", "pid"])("refuses %s as an integer", (k) =>
      refuse(withKey(base, k, 1n)),
    );
    test.each(["s", "r"])("refuses %s as null", (k) =>
      refuse(withKey(base, k, null)),
    );
    test.each(
      ["s", "r", "i", "pid"].flatMap((k) =>
        NON_CANONICAL_INT_TEXTS.map((t) => [k, t]),
      ),
    )("refuses %s = %j", (k, t) => refuse(withKey(base, k, t)));
    test.each(["p", "h"])("refuses %s as text", (k) =>
      refuse(withKey(base, k, "true")),
    );
    test.each(["p", "h"])("refuses %s as null", (k) =>
      refuse(withKey(base, k, null)),
    );
    test("refuses r beyond int32", () =>
      refuse(withKey(base, "r", "2147483648")));
    test("refuses an address of the wrong length", () =>
      refuse(withKey(base, "a", new Uint8Array(21))));
  });
});
