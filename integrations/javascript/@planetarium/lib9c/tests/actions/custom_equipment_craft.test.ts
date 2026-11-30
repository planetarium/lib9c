import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { CustomEquipmentCraft, decodeAction } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import { bytes, expectRefused, roundTrip } from "./unlock_decode_helpers.js";

const T = "custom_equipment_craft";
const cases = () => [
  new CustomEquipmentCraft({
    avatarAddress,
    craftList: [{ recipeId: 1, slotIndex: 0, iconId: 0 }],
  }),
  new CustomEquipmentCraft({
    avatarAddress,
    craftList: [
      { recipeId: 1, slotIndex: 0, iconId: 10131001 },
      { recipeId: 2, slotIndex: 1, iconId: 0 },
      { recipeId: 3, slotIndex: 2, iconId: 10231001 },
      { recipeId: 4, slotIndex: 3, iconId: 0 },
    ],
  }),
  new CustomEquipmentCraft({ avatarAddress, craftList: [] }),
  new CustomEquipmentCraft({
    avatarAddress,
    craftList: [{ recipeId: 2147483647, slotIndex: 7, iconId: -2147483648 }],
  }),
];

describe("CustomEquipmentCraft", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, CustomEquipmentCraft);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.craftList).toEqual(action.craftList);
    });

    test("values is a list, not a GameAction dictionary", () => {
      const action = cases()[0];
      expect(Array.isArray(rawValues(action))).toBe(true);
      expect(decodeAction(action.bencode())).toBeInstanceOf(
        CustomEquipmentCraft,
      );
    });

    const a = avatarAddress.toBytes();
    const craft = (r: Value = 1n, s: Value = 0n, i: Value = 0n): Value => [
      r,
      s,
      i,
    ];
    test.each<[string, Value]>([
      ["a dictionary", new BencodexDictionary([["a", a]])],
      [
        "a dictionary with id",
        new BencodexDictionary([
          ["id", bytes(16)],
          ["a", a],
        ]),
      ],
      ["an extra element", [a, [craft()], 0n]],
      ["a missing element", [a]],
      ["no elements", []],
      ["a 19-byte address", [bytes(19), [craft()]]],
      ["a 21-byte address", [bytes(21), [craft()]]],
      ["a text address", [avatarAddress.toHex(), [craft()]]],
      ["a craft list that is not a list", [a, craft()]],
      ["a craft with an extra element", [a, [[1n, 0n, 0n, 0n]]]],
      ["a craft with a missing element", [a, [[1n, 0n]]]],
      ["a craft that is a dictionary", [a, [new BencodexDictionary([])]]],
      ["a text recipeId", [a, [craft("1")]]],
      ["a text slotIndex", [a, [craft(1n, "0")]]],
      ["a text iconId", [a, [craft(1n, 0n, "0")]]],
      ["a boolean iconId", [a, [craft(1n, 0n, false)]]],
      ["an int32-overflowing recipeId", [a, [craft(2147483648n)]]],
      ["an int32-underflowing slotIndex", [a, [craft(1n, -2147483649n)]]],
      ["an int32-overflowing iconId", [a, [craft(1n, 0n, 1n << 40n)]]],
      ["a duplicated slotIndex", [a, [craft(1n, 1n), craft(2n, 1n)]]],
      ["null", null],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});

function rawValues(action: CustomEquipmentCraft): Value {
  return (action.bencode() as BencodexDictionary).get("values") as Value;
}
