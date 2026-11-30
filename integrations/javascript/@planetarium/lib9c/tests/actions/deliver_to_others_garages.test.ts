import type { Dictionary, Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  DeliverToOtherGarages,
  GARAGE,
  HashDigest,
  MINTERLESS_NCG,
  NCG,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { agentAddress, avatarAddress, fungibleIdA } from "./fixtures.js";
import {
  actionWith,
  encodedFav,
  expectRejected,
  expectRoundTrip,
  favHex,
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
  new DeliverToOtherGarages({
    recipientAgentAddress: agentAddress,
    fungibleAssetValues: [fav(NCG, 2)],
  }),
  new DeliverToOtherGarages({
    recipientAgentAddress: agentAddress,
    fungibleIdAndCounts: [[fungibleIdA, 1n]],
  }),
  new DeliverToOtherGarages({
    recipientAgentAddress: avatarAddress,
    fungibleAssetValues: [
      fav(NCG, 2),
      fav(MINTERLESS_NCG, 3),
      fav(CRYSTAL, "0.5"),
      fav(GARAGE, 7),
    ],
    fungibleIdAndCounts: [
      [fungibleIdA, 2147483647n],
      [fungibleIdB, 3n],
    ],
    memo: "MEMO",
  }),
];

describe("DeliverToOthersGarages", () => {
  describe("odin", () => {
    runTests("valid case", [
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(NCG, 2)],
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(NCG, 2)],
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      // With memo
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(NCG, 2)],
        memo: "MEMO",
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "MEMO",
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(NCG, 2)],
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "MEMO",
      }),
    ]);
  });
  describe("heimdall", () => {
    runTests("valid case", [
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(MINTERLESS_NCG, 2)],
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(MINTERLESS_NCG, 2)],
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
      }),
      // With memo
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(MINTERLESS_NCG, 2)],
        memo: "MEMO",
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "MEMO",
      }),
      new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(MINTERLESS_NCG, 2)],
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
        expect(decoded.recipientAgentAddress.toHex()).toBe(
          action.recipientAgentAddress.toHex(),
        );
        expect(decoded.fungibleAssetValues?.map(favHex)).toEqual(
          action.fungibleAssetValues?.map(favHex),
        );
        expect(itemsHex(decoded.fungibleIdAndCounts)).toEqual(
          itemsHex(action.fungibleIdAndCounts),
        );
        expect(decoded.memo).toBe(action.memo);
      },
    );

    test("an empty list or memo is written as null, like lib9c", () => {
      const action = new DeliverToOtherGarages({
        recipientAgentAddress: agentAddress,
        fungibleAssetValues: [fav(NCG, 1)],
        fungibleIdAndCounts: [],
        memo: "",
      });
      const l = (valuesOf(action) as Dictionary).get("l") as Value[];
      expect(l[2]).toBeNull();
      expect(l[3]).toBeNull();
      expectRoundTrip(action);
    });

    const base = valuesOf(decodeCases[2]);
    const bad = (values: Value) =>
      expectRejected(actionWith("deliver_to_others_garages", values));

    test("refuses an extra key", () => bad(withKeys(base, { memo: "x" })));
    test("refuses a missing id", () => bad(withKeys(base, { id: undefined })));
    test("refuses a 17-byte id", () =>
      bad(withKeys(base, { id: new Uint8Array(17) })));
    test("refuses l with 3 or 5 elements", () => {
      bad(withL(base, (l) => l.pop()));
      bad(withL(base, (l) => l.push(null)));
    });
    test("refuses a 21-byte recipient", () =>
      bad(
        withL(base, (l) => {
          l[0] = new Uint8Array(21);
        }),
      ));
    test("refuses an empty list instead of null", () => {
      bad(
        withL(base, (l) => {
          l[1] = [];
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
            l[1] = [encodedFav(n)];
          }),
        );
      }
    });
    test("refuses the same currency twice", () =>
      bad(
        withL(base, (l) => {
          l[1] = [encodedFav(1), encodedFav(2)];
        }),
      ));
    test("refuses a garage-balance pair where a bare amount belongs", () =>
      bad(
        withL(base, (l) => {
          l[1] = [[agentAddress.toBytes(), encodedFav(1)]];
        }),
      ));
    test("refuses a non-canonical currency", () => {
      for (const v of [tamperedCurrencyFav(), legacyCurrencyFav()]) {
        bad(
          withL(base, (l) => {
            l[1] = [v];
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
    test("refuses a count written as text", () =>
      bad(
        withL(base, (l) => {
          l[2] = [[fungibleIdA.toBytes(), "1"]];
        }),
      ));
    test("refuses a 20-byte fungible id", () =>
      bad(
        withL(base, (l) => {
          l[2] = [[agentAddress.toBytes(), 1n]];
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
