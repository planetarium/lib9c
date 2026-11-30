import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  BurnAsset,
  CRYSTAL,
  GARAGE,
  MINTERLESS_NCG,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { agentAddress, avatarAddress } from "./fixtures.js";
import {
  actionWith,
  encodedFav,
  expectRejected,
  expectRoundTrip,
  favHex,
  legacyCurrencyFav,
  tamperedCurrencyFav,
  valuesOf,
} from "./garage_decode_helpers.js";

const cases = [
  new BurnAsset({
    owner: agentAddress,
    amount: fav(CRYSTAL, 1),
    memo: "burn",
  }),
  new BurnAsset({
    owner: avatarAddress,
    amount: fav(GARAGE, "0.000000000000000001"),
    memo: "",
  }),
  new BurnAsset({
    owner: agentAddress,
    amount: fav(MINTERLESS_NCG, 2),
    memo: "x".repeat(79),
  }),
];

describe("BurnAsset", () => {
  runTests("valid case", cases);

  test("the constructor refuses a memo of 80 characters", () => {
    expect(
      () =>
        new BurnAsset({
          owner: agentAddress,
          amount: fav(CRYSTAL, 1),
          memo: "x".repeat(80),
        }),
    ).toThrow(RangeError);
  });

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c] as const))(
      "round-trips case %i",
      (_i, action) => {
        const decoded = expectRoundTrip(action);
        expect(decoded.owner.toHex()).toBe(action.owner.toHex());
        expect(favHex(decoded.amount)).toBe(favHex(action.amount));
        expect(decoded.memo).toBe(action.memo);
      },
    );

    const base = valuesOf(cases[0]) as Value[];
    const bad = (values: Value) =>
      expectRejected(actionWith("burn_asset", values));
    const replace = (i: number, v: Value): Value[] => {
      const copy = [...base];
      copy[i] = v;
      return copy;
    };

    test("refuses a dictionary instead of a list", () =>
      bad(new BencodexDictionary([["values", base]])));
    test("refuses 2 or 4 elements", () => {
      bad(base.slice(0, 2));
      bad([...base, null]);
    });
    test("refuses a 19-byte owner", () => bad(replace(0, new Uint8Array(19))));
    test("refuses a negative amount", () => bad(replace(1, encodedFav(-1))));
    test("refuses a non-canonical currency", () => {
      bad(replace(1, tamperedCurrencyFav()));
      bad(replace(1, legacyCurrencyFav()));
    });
    test("refuses a null or non-text memo", () => {
      bad(replace(2, null));
      bad(replace(2, 1n));
    });
    test("refuses a memo of 80 characters", () =>
      bad(replace(2, "x".repeat(80))));
  });
});
