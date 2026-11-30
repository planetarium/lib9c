import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { UnlockWorld } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  badIntTexts,
  bytes,
  expectRefused,
  guidA,
  roundTrip,
} from "./unlock_decode_helpers.js";

const T = "unlock_world2";
const cases = () => [
  new UnlockWorld({ id: guidA, avatarAddress, worldIds: [2] }),
  new UnlockWorld({ avatarAddress, worldIds: [4, 2, 3] }),
  new UnlockWorld({ avatarAddress, worldIds: [] }),
  new UnlockWorld({ avatarAddress, worldIds: [2147483647, -2147483648] }),
];

describe("UnlockWorld", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, UnlockWorld);
      expect(Uint8Array.from(decoded.id)).toEqual(Uint8Array.from(action.id));
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.worldIds).toEqual(action.worldIds);
    });

    const a = avatarAddress.toBytes();
    const v = (w: Value, addr: Value = a, extra: [string, Value][] = []) =>
      new BencodexDictionary([["id", guidA], ["w", w], ["a", addr], ...extra]);
    test.each<[string, Value]>([
      ["an extra key", v(["2"], a, [["x", 1n]])],
      [
        "a missing id",
        new BencodexDictionary([
          ["w", ["2"]],
          ["a", a],
        ]),
      ],
      [
        "a missing w",
        new BencodexDictionary([
          ["id", guidA],
          ["a", a],
        ]),
      ],
      [
        "a missing a",
        new BencodexDictionary([
          ["id", guidA],
          ["w", ["2"]],
        ]),
      ],
      [
        "a 15-byte id",
        new BencodexDictionary([
          ["id", bytes(15)],
          ["w", ["2"]],
          ["a", a],
        ]),
      ],
      ["a 21-byte address", v(["2"], bytes(21))],
      ["a null address", v(["2"], null)],
      ["w as a dictionary", v(new BencodexDictionary([["2", "2"]]))],
      ["an Integer world id", v([2n])],
      ["a duplicated world id", v(["2", "3", "3"])],
      ...badIntTexts.map((t): [string, Value] => [
        `a world id of ${JSON.stringify(t)}`,
        v([t]),
      ]),
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
