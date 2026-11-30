import { Address } from "@planetarium/account";
import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { ClaimPatrolReward } from "../../src/index.js";
import { bytes, expectRefused, roundTrip } from "./claims_decode_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const T = "claim_patrol_reward";
const cases = () => [
  new ClaimPatrolReward({ avatarAddress }),
  new ClaimPatrolReward({ avatarAddress: Address.fromBytes(bytes(20, 0)) }),
];
const aa = avatarAddress.toBytes();

describe("ClaimPatrolReward", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, ClaimPatrolReward);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
    });

    test.each<[string, Value]>([
      ["a 19-byte address", bytes(19)],
      ["a 21-byte address", bytes(21)],
      ["empty binary", new Uint8Array(0)],
      ["a text address", avatarAddress.toHex()],
      ["a dictionary", new BencodexDictionary([["aa", aa]])],
      ["a list holding the address", [aa]],
      ["null", null],
      ["an integer", 1n],
    ])("refuses %s", (_name, v) => expectRefused(T, v));
  });
});
