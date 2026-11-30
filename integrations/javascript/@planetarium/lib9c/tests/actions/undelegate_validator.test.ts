import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { UndelegateValidator } from "../../src/index.js";
import { runTests } from "./common.js";
import { expectRefused, roundTrip } from "./guild_decode_helpers.js";

const T = "undelegate_validator";
const cases = () => [
  new UndelegateValidator({ share: 1n }),
  new UndelegateValidator({ share: 5_000_000_000_000_000_000n }),
  new UndelegateValidator({ share: 10n ** 40n }),
];

describe("UndelegateValidator", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, UndelegateValidator);
      expect(decoded.share).toBe(action.share);
    });

    test.each<[string, Value]>([
      ["bare integer, not wrapped", 1n],
      ["empty list", []],
      ["extra list element", [1n, 1n]],
      ["zero share", [0n]],
      ["negative share", [-1n]],
      ["share as text", ["1"]],
      ["share as binary", [new Uint8Array([1])]],
      ["dictionary", new BencodexDictionary([["share", 1n]])],
      ["null", null],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
