import { Buffer } from "buffer";
import type { Dictionary, Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  GARAGE,
  HashDigest,
  NCG,
  UnloadFromMyGarages,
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

const cases = [
  new UnloadFromMyGarages({
    recipientAvatarAddress: avatarAddress,
    fungibleAssetValues: [[agentAddress, fav(NCG, 2)]],
  }),
  new UnloadFromMyGarages({
    recipientAvatarAddress: avatarAddress,
    fungibleIdAndCounts: [[fungibleIdA, 1n]],
  }),
  new UnloadFromMyGarages({
    recipientAvatarAddress: avatarAddress,
    fungibleAssetValues: [
      [agentAddress, fav(NCG, 2)],
      [agentAddress, fav(CRYSTAL, "1.5")],
      [avatarAddress, fav(NCG, 3)],
      [avatarAddress, fav(GARAGE, 4)],
    ],
    fungibleIdAndCounts: [
      [fungibleIdA, 2147483647n],
      [fungibleIdB, 3n],
    ],
    memo: "MEMO",
  }),
];

describe("UnloadFromMyGarages", () => {
  runTests("valid case", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c] as const))(
      "round-trips case %i",
      (_i, action) => {
        const decoded = expectRoundTrip(action);
        expect(hex(decoded.id)).toBe(hex(action.id));
        expect(decoded.recipientAvatarAddress.toHex()).toBe(
          action.recipientAvatarAddress.toHex(),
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
      const action = new UnloadFromMyGarages({
        recipientAvatarAddress: avatarAddress,
        fungibleAssetValues: [],
        fungibleIdAndCounts: [[fungibleIdA, 1n]],
        memo: "",
      });
      const l = (valuesOf(action) as Dictionary).get("l") as Value[];
      expect(l[1]).toBeNull();
      expect(l[3]).toBeNull();
      expectRoundTrip(action);
    });

    const base = valuesOf(cases[2]);
    const typeId = "unload_from_my_garages";
    const bad = (values: Parameters<typeof actionWith>[1]) =>
      expectRejected(actionWith(typeId, values));

    test("refuses an extra key", () => bad(withKeys(base, { memo: "x" })));
    test("refuses a missing id", () => bad(withKeys(base, { id: undefined })));
    test("refuses a missing l", () => bad(withKeys(base, { l: undefined })));
    test("refuses a 15-byte id", () =>
      bad(withKeys(base, { id: new Uint8Array(15) })));
    test("refuses l with 3 elements", () => bad(withL(base, (l) => l.pop())));
    test("refuses l with 5 elements", () =>
      bad(withL(base, (l) => l.push(null))));
    test("refuses a 19-byte avatar", () =>
      bad(
        withL(base, (l) => {
          l[0] = new Uint8Array(19);
        }),
      ));
    test("refuses a null avatar", () =>
      bad(
        withL(base, (l) => {
          l[0] = null;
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
    test("refuses a memo that is not text", () =>
      bad(
        withL(base, (l) => {
          l[3] = 1n;
        }),
      ));
    test("refuses a zero or negative amount", () => {
      for (const n of [0, -1]) {
        bad(
          withL(base, (l) => {
            l[1] = [[agentAddress.toBytes(), encodedFav(n)]];
          }),
        );
      }
    });
    test("refuses the same address and currency twice", () =>
      bad(
        withL(base, (l) => {
          l[1] = [
            [agentAddress.toBytes(), encodedFav(1)],
            [agentAddress.toBytes(), encodedFav(2)],
          ];
        }),
      ));
    test("refuses a balance pair with an extra element", () =>
      bad(
        withL(base, (l) => {
          l[1] = [[agentAddress.toBytes(), encodedFav(1), null]];
        }),
      ));
    test("refuses a non-canonical currency", () => {
      for (const v of [tamperedCurrencyFav(), legacyCurrencyFav()]) {
        bad(
          withL(base, (l) => {
            l[1] = [[agentAddress.toBytes(), v]];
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
    test("refuses a 31- or 33-byte fungible id", () => {
      for (const n of [31, 33]) {
        bad(
          withL(base, (l) => {
            l[2] = [[new Uint8Array(n), 1n]];
          }),
        );
      }
    });
    test("refuses the same fungible id twice", () =>
      bad(
        withL(base, (l) => {
          l[2] = [
            [fungibleIdA.toBytes(), 1n],
            [Buffer.from(fungibleIdA.toBytes()), 2n],
          ];
        }),
      ));
    test("refuses an item pair with an extra element", () =>
      bad(
        withL(base, (l) => {
          l[2] = [[fungibleIdA.toBytes(), 1n, true]];
        }),
      ));
  });
});
