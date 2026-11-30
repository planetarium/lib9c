import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { UnlockEquipmentRecipe } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  badIntTexts,
  bytes,
  expectRefused,
  guidA,
  roundTrip,
} from "./unlock_decode_helpers.js";

const T = "unlock_equipment_recipe2";
const cases = () => [
  new UnlockEquipmentRecipe({ id: guidA, avatarAddress, recipeIds: [2] }),
  new UnlockEquipmentRecipe({ avatarAddress, recipeIds: [2, 3, 4, 10, 9] }),
  new UnlockEquipmentRecipe({ avatarAddress, recipeIds: [] }),
  new UnlockEquipmentRecipe({
    avatarAddress,
    recipeIds: [2147483647, -2147483648],
  }),
];

describe("UnlockEquipmentRecipe", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, UnlockEquipmentRecipe);
      expect(Uint8Array.from(decoded.id)).toEqual(Uint8Array.from(action.id));
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.recipeIds).toEqual(action.recipeIds);
    });

    const a = avatarAddress.toBytes();
    const v = (r: Value, addr: Value = a, extra: [string, Value][] = []) =>
      new BencodexDictionary([["id", guidA], ["r", r], ["a", addr], ...extra]);
    test.each<[string, Value]>([
      ["an extra key", v(["2"], a, [["x", 1n]])],
      [
        "a missing id",
        new BencodexDictionary([
          ["r", ["2"]],
          ["a", a],
        ]),
      ],
      [
        "a missing r",
        new BencodexDictionary([
          ["id", guidA],
          ["a", a],
        ]),
      ],
      [
        "a missing a",
        new BencodexDictionary([
          ["id", guidA],
          ["r", ["2"]],
        ]),
      ],
      [
        "a 17-byte id",
        new BencodexDictionary([
          ["id", bytes(17)],
          ["r", ["2"]],
          ["a", a],
        ]),
      ],
      ["a 19-byte address", v(["2"], bytes(19))],
      ["a text address", v(["2"], avatarAddress.toHex())],
      ["r as a text", v("2")],
      ["an Integer recipe id", v([2n])],
      ["a duplicated recipe id", v(["2", "3", "2"])],
      ...badIntTexts.map((t): [string, Value] => [
        `a recipe id of ${JSON.stringify(t)}`,
        v(["2", t]),
      ]),
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
