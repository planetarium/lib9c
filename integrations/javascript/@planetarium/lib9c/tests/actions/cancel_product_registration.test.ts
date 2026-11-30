import type { Value } from "@planetarium/bencodex";
import { encodeFungibleAssetValue } from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  CancelProductRegistration,
  ItemProductInfo,
  NCG,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  type Check,
  csharpReadsFile,
  currencyWithUnknownKey,
  favHex,
  favProduct,
  hex,
  itemProduct,
  rejects,
  roundTrip,
  sellerAvatar,
  setAt,
  tamper,
  valuesOf,
  withValues,
} from "./market_common.js";

const own = { own: true };

const cases = [
  () =>
    new CancelProductRegistration({
      avatarAddress,
      productInfos: [itemProduct(1, own)],
      chargeAp: false,
    }),
  () =>
    new CancelProductRegistration({
      avatarAddress,
      productInfos: [
        itemProduct(1, own),
        itemProduct(2, { ...own, type: "Fungible" }),
        favProduct(3, own),
        itemProduct(4, { ...own, legacy: true }),
      ],
      chargeAp: true,
    }),
  () =>
    new CancelProductRegistration({
      avatarAddress,
      productInfos: Array.from({ length: 100 }, (_, i) =>
        i % 2 ? itemProduct(i, own) : favProduct(i, own),
      ),
      chargeAp: false,
    }),
];

const run = (checks: Check[]) => test.each(checks)("%s", (_name, f) => f());

const base = cases[1]();
const p = (f: (list: Value) => Value) => () => tamper(base, "p", f);
const info = (i: number, j: number, f: (v: Value) => Value) =>
  p((list) => setAt(list, i, (x) => setAt(x, j, f)));

describe("CancelProductRegistration", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases.slice(0, -1));
    run(csharpReadsFile("largest case", cases.slice(-1)));
  });

  describe("round trip", () =>
    run(
      roundTrip("case", cases, (o, d) => {
        expect(d.avatarAddress.equals(o.avatarAddress)).toBe(true);
        expect(d.chargeAp).toBe(o.chargeAp);
        expect(hex(d.id)).toBe(hex(o.id));
        expect(d.productInfos.length).toBe(o.productInfos.length);
        d.productInfos.forEach((x, i) => {
          const y = o.productInfos[i];
          expect(x.constructor).toBe(y.constructor);
          expect(hex(x.productId)).toBe(hex(y.productId));
          expect(favHex(x.price)).toBe(favHex(y.price));
          expect(x.type).toBe(y.type);
          if (x instanceof ItemProductInfo && y instanceof ItemProductInfo) {
            expect(x.legacy).toBe(y.legacy);
            expect(x.itemSubType).toBe(y.itemSubType);
            expect(hex(x.tradableId)).toBe(hex(y.tradableId));
          }
        });
      }),
    ));

  describe("strict decoding", () =>
    run(
      rejects([
        ["an extra key", () => withValues(base, { ...valuesOf(base), x: 1n })],
        ["missing c", () => tamper(base, "c", () => undefined)],
        ["c as integer", () => tamper(base, "c", () => 1n)],
        ["missing p", () => tamper(base, "p", () => undefined)],
        ["a of 19 bytes", () => tamper(base, "a", () => new Uint8Array(19))],
        ["empty list", p(() => [])],
        [
          "101 products",
          p(() =>
            Array.from({ length: 101 }, (_, i) =>
              itemProduct(i, own).serialize(),
            ),
          ),
        ],
        ["an extra item info element", info(0, 8, () => "x")],
        ["an extra fav info element", info(2, 5, () => "x")],
        ["a fav info typed as an item", info(2, 4, () => "Fungible")],
        ["itemSubType by number", info(0, 6, () => "6")],
        ["legacy as text", info(3, 5, () => "true")],
        ["productId of 17 bytes", info(0, 0, () => new Uint8Array(17))],
        ["someone else's product", info(0, 3, () => sellerAvatar.toBytes())],
        [
          "price negative",
          info(0, 1, () => encodeFungibleAssetValue(fav(NCG, -1))),
        ],
        [
          "price currency with an unknown key",
          info(2, 1, (x) => [currencyWithUnknownKey(), (x as Value[])[1]]),
        ],
        [
          "the same product twice",
          p((l) => [...(l as Value[]), (l as Value[])[0]]),
        ],
      ]),
    ));
});
