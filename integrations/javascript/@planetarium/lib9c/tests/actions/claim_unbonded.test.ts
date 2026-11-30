import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, test } from "vitest";
import { ClaimUnbonded } from "../../src/index.js";
import { expectRefused, roundTrip } from "./claims_decode_helpers.js";
import { runTests } from "./common.js";

const notNull: [string, Value][] = [
  ["an empty dictionary", new BencodexDictionary([])],
  [
    "a dictionary with an id",
    new BencodexDictionary([["id", new Uint8Array(16)]]),
  ],
  ["an empty list", []],
  ["a list holding null", [null]],
  ["empty text", ""],
  ["empty binary", new Uint8Array(0)],
  ["false", false],
  ["zero", 0n],
];

describe("ClaimUnbonded", () => {
  runTests("valid case", [new ClaimUnbonded()]);

  describe("decode", () => {
    test("round-trips", () => {
      roundTrip(new ClaimUnbonded(), ClaimUnbonded);
    });

    test.each(notNull)("refuses %s", (_name, v) =>
      expectRefused("claim_unbonded", v),
    );
  });
});
