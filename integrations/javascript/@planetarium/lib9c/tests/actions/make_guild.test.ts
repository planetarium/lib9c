import { Address } from "@planetarium/account";
import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { MakeGuild } from "../../src/index.js";
import { runTests } from "./common.js";
import { validatorAddress } from "./fixtures.js";
import { bytes, expectRefused, roundTrip } from "./guild_decode_helpers.js";

const T = "make_guild";

const cases = () => [
  new MakeGuild({ validatorAddress: validatorAddress }),
  new MakeGuild({ validatorAddress: Address.fromBytes(bytes(20, 0)) }),
];

describe("MakeGuild", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, MakeGuild);
      expect(decoded.validatorAddress.equals(action.validatorAddress)).toBe(
        true,
      );
    });

    const addr = validatorAddress.toBytes();
    test.each<[string, Value]>([
      [
        "an extra key",
        new BencodexDictionary([
          ["va", addr],
          ["x", 1n],
        ]),
      ],
      ["a missing key", new BencodexDictionary([])],
      ["the wrong key", new BencodexDictionary([["ga", addr]])],
      [
        "a binary key",
        new BencodexDictionary([[new TextEncoder().encode("va"), addr]]),
      ],
      ["a 19-byte address", new BencodexDictionary([["va", bytes(19)]])],
      ["a 21-byte address", new BencodexDictionary([["va", bytes(21)]])],
      [
        "a text address",
        new BencodexDictionary([["va", validatorAddress.toHex()]]),
      ],
      ["an integer address", new BencodexDictionary([["va", 1n]])],
      ["a null address", new BencodexDictionary([["va", null]])],
      ["a bare address", addr],
      ["a list", [addr]],
      ["null", null],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
