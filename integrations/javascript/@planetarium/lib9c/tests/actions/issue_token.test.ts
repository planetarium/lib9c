import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  GARAGE,
  IssueToken,
  MEAD,
  MINTERLESS_NCG,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  actionWith,
  encodedFav,
  expectRejected,
  expectRoundTrip,
  favHex,
  legacyCurrencyFav,
  tamperedCurrencyFav,
  valuesOf,
  withKeys,
} from "./garage_decode_helpers.js";

const cases = [
  new IssueToken({
    avatarAddress,
    fungibleAssetValues: [fav(CRYSTAL, 1)],
    items: [],
  }),
  new IssueToken({
    avatarAddress,
    fungibleAssetValues: [],
    items: [{ id: 600201, count: 10, tradable: true }],
  }),
  new IssueToken({
    avatarAddress,
    fungibleAssetValues: [
      fav(CRYSTAL, "1.5"),
      fav(MINTERLESS_NCG, 2),
      fav(MEAD, 3),
      fav(GARAGE, 4),
      fav(CRYSTAL, 1),
    ],
    items: [
      { id: 600201, count: 10, tradable: true },
      { id: 600201, count: 2147483647, tradable: false },
      { id: 500000, count: 0, tradable: true },
    ],
  }),
  new IssueToken({
    avatarAddress,
    fungibleAssetValues: [],
    items: [],
  }),
];

describe("IssueToken", () => {
  runTests("valid case", cases);

  test("the constructor refuses a non-int32 id or count", () => {
    for (const item of [
      { id: 2147483648, count: 1, tradable: true },
      { id: 1, count: 1.5, tradable: true },
    ]) {
      expect(
        () =>
          new IssueToken({
            avatarAddress,
            fungibleAssetValues: [],
            items: [item],
          }),
      ).toThrow(RangeError);
    }
  });

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c] as const))(
      "round-trips case %i",
      (_i, action) => {
        const decoded = expectRoundTrip(action);
        expect(decoded.avatarAddress.toHex()).toBe(
          action.avatarAddress.toHex(),
        );
        expect(decoded.fungibleAssetValues.map(favHex)).toEqual(
          action.fungibleAssetValues.map(favHex),
        );
        expect(decoded.items).toEqual(action.items);
      },
    );

    const base = valuesOf(cases[2]);
    const bad = (values: Value) =>
      expectRejected(actionWith("issue_token", values));
    const item = (...xs: Value[]) => withKeys(base, { i: [xs] });

    test("refuses an extra key", () => bad(withKeys(base, { id: null })));
    test("refuses a missing key", () => {
      bad(withKeys(base, { a: undefined }));
      bad(withKeys(base, { f: undefined }));
      bad(withKeys(base, { i: undefined }));
    });
    test("refuses null lists", () => {
      bad(withKeys(base, { f: null }));
      bad(withKeys(base, { i: null }));
    });
    test("refuses a 21-byte avatar", () =>
      bad(withKeys(base, { a: new Uint8Array(21) })));
    test("refuses a negative amount", () =>
      bad(withKeys(base, { f: [encodedFav(-1, CRYSTAL)] })));
    test("refuses a non-canonical currency", () => {
      bad(withKeys(base, { f: [tamperedCurrencyFav()] }));
      bad(withKeys(base, { f: [legacyCurrencyFav()] }));
    });
    test("refuses an item with 2 or 4 elements", () => {
      bad(item(1n, 1n));
      bad(item(1n, 1n, true, null));
    });
    test("refuses an item id or count written as text", () => {
      bad(item("1", 1n, true));
      bad(item(1n, "1", true));
    });
    test("refuses tradable written as an integer", () => bad(item(1n, 1n, 1n)));
    test("refuses a negative count", () => bad(item(1n, -1n, true)));
    test("refuses an id or count beyond int32", () => {
      bad(item(2147483648n, 1n, true));
      bad(item(-2147483649n, 1n, true));
      bad(item(1n, 2147483648n, true));
    });
    test("refuses a list where the dictionary belongs", () =>
      bad([avatarAddress.toBytes(), [], []]));
    test("refuses binary keys", () =>
      bad(
        new BencodexDictionary([
          [new Uint8Array([0x61]), avatarAddress.toBytes()],
          ["f", []],
          ["i", []],
        ]),
      ));
  });
});
