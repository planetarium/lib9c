import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { DEFAULT_REFILL_MEAD, RequestPledge } from "../../src/index.js";
import { runTests } from "./common.js";
import { agentAddress } from "./fixtures.js";
import { bytes, expectRefused, roundTrip } from "./guild_decode_helpers.js";

const T = "request_pledge";
const cases = () => [
  new RequestPledge({ agentAddress }),
  new RequestPledge({ agentAddress, refillMead: 0 }),
  new RequestPledge({ agentAddress, refillMead: 1 }),
  new RequestPledge({ agentAddress, refillMead: 2147483647 }),
];

describe("RequestPledge", () => {
  runTests("valid case", cases());

  test("defaults refillMead to 4", () => {
    expect(DEFAULT_REFILL_MEAD).toBe(4);
    expect(new RequestPledge({ agentAddress }).refillMead).toBe(4);
  });

  test.each([-1, 1.5, 2147483648, Number.NaN])(
    "constructor refuses refillMead %s",
    (refillMead) =>
      expect(() => new RequestPledge({ agentAddress, refillMead })).toThrow(
        RangeError,
      ),
  );

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, RequestPledge);
      expect(decoded.agentAddress.equals(agentAddress)).toBe(true);
      expect(decoded.refillMead).toBe(action.refillMead);
    });

    test("refill is text, as lib9c serializes int", () => {
      const values = new RequestPledge({
        agentAddress,
      }).bencode() as unknown as {
        get(k: string): Value;
      };
      expect(values.get("values")).toEqual([agentAddress.toBytes(), "4"]);
    });

    const addr = agentAddress.toBytes();
    test.each<[string, Value]>([
      ["refill as an integer", [addr, 4n]],
      ["a leading space", [addr, " 4"]],
      ["a trailing space", [addr, "4 "]],
      ["a leading zero", [addr, "04"]],
      ["a plus sign", [addr, "+4"]],
      ["a negative refill", [addr, "-1"]],
      ["a decimal refill", [addr, "4.0"]],
      ["an int32 overflow", [addr, "2147483648"]],
      ["empty refill", [addr, ""]],
      ["a missing refill", [addr]],
      ["an extra element", [addr, "4", "4"]],
      ["swapped elements", ["4", addr]],
      ["a 19-byte address", [bytes(19), "4"]],
      ["a 21-byte address", [bytes(21), "4"]],
      ["a text address", [agentAddress.toHex(), "4"]],
      ["an empty list", []],
      ["a bare address", addr],
      [
        "a dictionary",
        new BencodexDictionary([
          ["agentAddress", addr],
          ["refillMead", "4"],
        ]),
      ],
      ["null", null],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
