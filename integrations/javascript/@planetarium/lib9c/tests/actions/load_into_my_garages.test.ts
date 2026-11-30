import type { Dictionary, Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  GARAGE,
  HashDigest,
  LoadIntoMyGarages,
  MINTERLESS_NCG,
  NCG,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { agentAddress, avatarAddress, fungibleIdA } from "./fixtures.js";
import {
  actionWith,
  balancesHex,
  encodedFav,
  expectRejected,
  expectRoundTrip,
  hex,
  itemsHex,
  legacyCurrencyFav,
  tamperedCurrencyFav,
  valuesOf,
  withKeys,
  withL,
} from "./garage_decode_helpers.js";

const fungibleIdB = HashDigest.fromHex(
  "SHA256",
  "2b755098a2bc0659a063107df62e2ff9b3cdaba34d96b79519f504b996f53821",
);

const decodeCases = [
  new LoadIntoMyGarages({
    fungibleAssetValues: [[agentAddress, fav(NCG, 2)]],
  }),
  new LoadIntoMyGarages({
    avatarAddress,
    fungibleIdAndCounts: [[fungibleIdA, 1n]],
  }),
  new LoadIntoMyGarages({
    fungibleAssetValues: [
      [agentAddress, fav(NCG, 2)],
      [agentAddress, fav(CRYSTAL, "0.5")],
      [avatarAddress, fav(NCG, 3)],
      [avatarAddress, fav(GARAGE, 1)],
    ],
    avatarAddress,
    fungibleIdAndCounts: [
      [fungibleIdA, 2147483647n],
      [fungibleIdB, 3n],
    ],
    memo: "MEMO",
  }),
];

describe("LoadIntoMyGarages", () => {
  describe("odin", () => {
    runTests("valid case", [
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(NCG, 2)]],
      }),
      new LoadIntoMyGarages({
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(NCG, 2)]],
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      // With memo
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(NCG, 2)]],
        memo: "MEMO",
      }),
      new LoadIntoMyGarages({
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "MEMO",
      }),
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(NCG, 2)]],
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "MEMO",
      }),
    ]);
  });
  describe("heimdall", () => {
    runTests("valid case", [
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(MINTERLESS_NCG, 2)]],
      }),
      new LoadIntoMyGarages({
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(MINTERLESS_NCG, 2)]],
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      // With memo
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(MINTERLESS_NCG, 2)]],
        memo: "MEMO",
      }),
      new LoadIntoMyGarages({
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "MEMO",
      }),
      new LoadIntoMyGarages({
        fungibleAssetValues: [[agentAddress, fav(MINTERLESS_NCG, 2)]],
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "MEMO",
      }),
    ]);
  });
  describe("multiple entries", () => {
    runTests("valid case", [decodeCases[2]]);
  });

  describe("decode", () => {
    test.each(decodeCases.map((c, i) => [i, c] as const))(
      "round-trips case %i",
      (_i, action) => {
        const decoded = expectRoundTrip(action);
        expect(hex(decoded.id)).toBe(hex(action.id));
        expect(decoded.avatarAddress?.toHex()).toBe(
          action.avatarAddress?.toHex(),
        );
        expect(balancesHex(decoded.fungibleAssetValues)).toEqual(
          balancesHex(action.fungibleAssetValues),
        );
        expect(itemsHex(decoded.fungibleIdAndCounts)).toEqual(
          itemsHex(action.fungibleIdAndCounts),
        );
        expect(decoded.memo).toBe(action.memo);
      },
    );

    test("an empty list or memo is written as null, like lib9c", () => {
      const action = new LoadIntoMyGarages({
        fungibleAssetValues: [],
        avatarAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "",
      });
      const l = (valuesOf(action) as Dictionary).get("l") as Value[];
      expect(l[0]).toBeNull();
      expect(l[3]).toBeNull();
      expectRoundTrip(action);
    });

    const base = valuesOf(decodeCases[2]);
    const bad = (values: Value) =>
      expectRejected(actionWith("load_into_my_garages", values));

    test("refuses an extra key", () => bad(withKeys(base, { a: null })));
    test("refuses a missing id", () => bad(withKeys(base, { id: undefined })));
    test("refuses l with 3 or 5 elements", () => {
      bad(withL(base, (l) => l.pop()));
      bad(withL(base, (l) => l.push(null)));
    });
    test("refuses a 19-byte avatar", () =>
      bad(
        withL(base, (l) => {
          l[1] = new Uint8Array(19);
        }),
      ));
    test("refuses an avatar written as text", () =>
      bad(
        withL(base, (l) => {
          l[1] = avatarAddress.toHex();
        }),
      ));
    test("refuses an empty list instead of null", () => {
      bad(
        withL(base, (l) => {
          l[0] = [];
        }),
      );
      bad(
        withL(base, (l) => {
          l[2] = [];
        }),
      );
    });
    test("refuses an empty memo", () =>
      bad(
        withL(base, (l) => {
          l[3] = "";
        }),
      ));
    test("refuses a zero or negative amount", () => {
      for (const n of [0, -1]) {
        bad(
          withL(base, (l) => {
            l[0] = [[agentAddress.toBytes(), encodedFav(n)]];
          }),
        );
      }
    });
    test("refuses the same address and currency twice", () =>
      bad(
        withL(base, (l) => {
          l[0] = [
            [agentAddress.toBytes(), encodedFav(1)],
            [agentAddress.toBytes(), encodedFav(2)],
          ];
        }),
      ));
    test("refuses a non-canonical currency", () => {
      for (const v of [tamperedCurrencyFav(), legacyCurrencyFav()]) {
        bad(
          withL(base, (l) => {
            l[0] = [[agentAddress.toBytes(), v]];
          }),
        );
      }
    });
    test("refuses a zero, negative or over-int32 count", () => {
      for (const n of [0n, -1n, 2147483648n]) {
        bad(
          withL(base, (l) => {
            l[2] = [[fungibleIdA.toBytes(), n]];
          }),
        );
      }
    });
    test("refuses a 31-byte fungible id", () =>
      bad(
        withL(base, (l) => {
          l[2] = [[new Uint8Array(31), 1n]];
        }),
      ));
    test("refuses the same fungible id twice", () =>
      bad(
        withL(base, (l) => {
          l[2] = [
            [fungibleIdA.toBytes(), 1n],
            [fungibleIdA.toBytes(), 2n],
          ];
        }),
      ));
  });
});
