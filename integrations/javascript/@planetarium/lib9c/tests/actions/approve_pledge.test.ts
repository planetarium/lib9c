import { Address } from "@planetarium/account";
import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { ApprovePledge } from "../../src/index.js";
import { runTests } from "./common.js";
import { patronAddress } from "./fixtures.js";
import { bytes, expectRefused, roundTrip } from "./guild_decode_helpers.js";

const T = "approve_pledge";
const cases = () => [
  new ApprovePledge({ patronAddress }),
  new ApprovePledge({ patronAddress: Address.fromBytes(bytes(20, 0)) }),
];

describe("ApprovePledge", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, ApprovePledge);
      expect(decoded.patronAddress.equals(action.patronAddress)).toBe(true);
    });

    const addr = patronAddress.toBytes();
    test.each<[string, Value]>([
      ["a 19-byte address", bytes(19)],
      ["a 21-byte address", bytes(21)],
      ["an empty binary", new Uint8Array(0)],
      ["a text address", patronAddress.toHex()],
      ["an integer", 1n],
      ["null", null],
      ["a list", [addr]],
      ["a dictionary", new BencodexDictionary([["patronAddress", addr]])],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
