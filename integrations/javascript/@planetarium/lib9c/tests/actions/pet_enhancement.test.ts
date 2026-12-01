import { describe, expect, test } from "vitest";
import { PetEnhancement, uuidToGuidBytes } from "../../src/index.js";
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

const T = "pet_enhancement";
const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const cases = () => [
  new PetEnhancement({ id, avatarAddress, petId: 1001, targetLevel: 1 }),
  new PetEnhancement({ id, avatarAddress, petId: 1003, targetLevel: 30 }),
  new PetEnhancement({ avatarAddress, petId: 0, targetLevel: 2147483647 }),
];

describe("PetEnhancement", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, PetEnhancement);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.petId).toBe(action.petId);
      expect(decoded.targetLevel).toBe(action.targetLevel);
      expect(hex(decoded.id)).toBe(hex(action.id));
    });

    const base = valuesOf(cases()[1]);
    gameActionRefusals(T, base, "a");
    intTextRefusals(T, base, "p");
    intTextRefusals(T, base, "t");
    test.each(["0", "-1", "-2147483648"])("refuses targetLevel %s", (t) =>
      expectRefused(T, withKey(base, "t", t)),
    );
  });
});
