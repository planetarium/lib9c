import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { UnlockCombinationSlot } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  bytes,
  expectRefused,
  guidA,
  roundTrip,
} from "./unlock_decode_helpers.js";

const T = "unlock_combination_slot";
const cases = () => [
  new UnlockCombinationSlot({ id: guidA, avatarAddress, slotIndex: 4 }),
  new UnlockCombinationSlot({ avatarAddress, slotIndex: 7 }),
  new UnlockCombinationSlot({ avatarAddress, slotIndex: 0 }),
  new UnlockCombinationSlot({ avatarAddress, slotIndex: -2147483648 }),
];

describe("UnlockCombinationSlot", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, UnlockCombinationSlot);
      expect(Uint8Array.from(decoded.id)).toEqual(Uint8Array.from(action.id));
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.slotIndex).toBe(action.slotIndex);
    });

    const a = avatarAddress.toBytes();
    const v = (s: Value, addr: Value = a, extra: [string, Value][] = []) =>
      new BencodexDictionary([["id", guidA], ["a", addr], ["s", s], ...extra]);
    test.each<[string, Value]>([
      ["an extra key", v(4n, a, [["x", 1n]])],
      [
        "a missing id",
        new BencodexDictionary([
          ["a", a],
          ["s", 4n],
        ]),
      ],
      [
        "a missing a",
        new BencodexDictionary([
          ["id", guidA],
          ["s", 4n],
        ]),
      ],
      [
        "a missing s",
        new BencodexDictionary([
          ["id", guidA],
          ["a", a],
        ]),
      ],
      [
        "a 17-byte id",
        new BencodexDictionary([
          ["id", bytes(17)],
          ["a", a],
          ["s", 4n],
        ]),
      ],
      [
        "a text id",
        new BencodexDictionary([
          ["id", "x"],
          ["a", a],
          ["s", 4n],
        ]),
      ],
      ["a 19-byte address", v(4n, bytes(19))],
      ["a text address", v(4n, avatarAddress.toHex())],
      ["a text slot index", v("4")],
      ["a boolean slot index", v(true)],
      ["an int32-overflowing slot index", v(2147483648n)],
      ["an int32-underflowing slot index", v(-2147483649n)],
      ["a list", [a, 4n]],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
