import { Address } from "@planetarium/account";
import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { MoveGuild } from "../../src/index.js";
import { runTests } from "./common.js";
import { bytes, expectRefused, roundTrip } from "./guild_decode_helpers.js";

const T = "move_guild";
const guildAddress = Address.fromHex(
  "0xd928ae87311dead490c986c24cc23c37eff892f2",
  true,
);
const cases = () => [
  new MoveGuild({ guildAddress: guildAddress }),
  new MoveGuild({ guildAddress: Address.fromBytes(bytes(20, 0)) }),
];

describe("MoveGuild", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, MoveGuild);
      expect(decoded.guildAddress.equals(action.guildAddress)).toBe(true);
    });

    const addr = guildAddress.toBytes();
    test.each<[string, Value]>([
      [
        "an extra key",
        new BencodexDictionary([
          ["ga", addr],
          ["x", 1n],
        ]),
      ],
      ["a missing key", new BencodexDictionary([])],
      ["the wrong key", new BencodexDictionary([["va", addr]])],
      [
        "a binary key",
        new BencodexDictionary([[new TextEncoder().encode("ga"), addr]]),
      ],
      ["a 19-byte address", new BencodexDictionary([["ga", bytes(19)]])],
      ["a 21-byte address", new BencodexDictionary([["ga", bytes(21)]])],
      [
        "a text address",
        new BencodexDictionary([["ga", guildAddress.toHex()]]),
      ],
      ["an integer address", new BencodexDictionary([["ga", 1n]])],
      ["a null address", new BencodexDictionary([["ga", null]])],
      ["a bare address", addr],
      ["a list", [addr]],
      ["null", null],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
