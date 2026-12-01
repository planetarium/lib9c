import type { Value } from "@planetarium/bencodex";
import { encodeFungibleAssetValue } from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  AssetInfo,
  FavProductInfo,
  ItemProductInfo,
  NCG,
  type ReRegisterInfo,
  ReRegisterProduct,
  RegisterInfo,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress, patronAddress } from "./fixtures.js";
import {
  type Check,
  assetRegister,
  fakeNcgPrices,
  favHex,
  favProduct,
  guid,
  hex,
  itemProduct,
  itemRegister,
  rejects,
  roundTrip,
  sellerAvatar,
  setAt,
  tamper,
  valuesOf,
  withValues,
} from "./market_common.js";

const itemPair = (
  n: number,
  opts: { type?: "Fungible" | "NonFungible"; legacy?: boolean } = {},
): ReRegisterInfo => [
  itemProduct(n, { ...opts, own: true }),
  itemRegister(n, {
    type: opts.type,
    count: opts.type === "Fungible" ? 5 : 1,
  }),
];

const favPair = (n: number): ReRegisterInfo => [
  favProduct(n, { own: true }),
  assetRegister(n),
];

const cases = [
  () =>
    new ReRegisterProduct({
      avatarAddress,
      reRegisterInfos: [itemPair(1)],
      chargeAp: false,
    }),
  () =>
    new ReRegisterProduct({
      avatarAddress,
      reRegisterInfos: [
        itemPair(1),
        itemPair(2, { type: "Fungible" }),
        favPair(3),
        itemPair(4, { legacy: true }),
      ],
      chargeAp: true,
    }),
  () =>
    new ReRegisterProduct({
      avatarAddress,
      reRegisterInfos: Array.from({ length: 100 }, (_, i) =>
        i % 2 ? itemPair(i) : favPair(i),
      ),
      chargeAp: false,
    }),
];

const run = (checks: Check[]) => test.each(checks)("%s", (_name, f) => f());

const base = cases[1]();
const r = (f: (list: Value) => Value) => () => tamper(base, "r", f);
/** Replace element `k` of side `j` (0 product, 1 register) of pair `i`. */
const side = (i: number, j: number, k: number, f: (v: Value) => Value) =>
  r((list) => setAt(list, i, (pair) => setAt(pair, j, (x) => setAt(x, k, f))));
const pairAt = (i: number, f: (v: Value) => Value) =>
  r((list) => setAt(list, i, f));

describe("ReRegisterProduct", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  describe("round trip", () =>
    run(
      roundTrip("case", cases, (o, d) => {
        expect(d.avatarAddress.equals(o.avatarAddress)).toBe(true);
        expect(d.chargeAp).toBe(o.chargeAp);
        expect(hex(d.id)).toBe(hex(o.id));
        expect(d.reRegisterInfos.length).toBe(o.reRegisterInfos.length);
        d.reRegisterInfos.forEach(([dp, dr], i) => {
          const [op, or] = o.reRegisterInfos[i];
          expect(dp.constructor).toBe(op.constructor);
          expect(dr.constructor).toBe(or.constructor);
          expect(hex(dp.productId)).toBe(hex(op.productId));
          expect(favHex(dp.price)).toBe(favHex(op.price));
          expect(favHex(dr.price)).toBe(favHex(or.price));
          if (dp instanceof ItemProductInfo && dr instanceof RegisterInfo) {
            expect(hex(dr.tradableId)).toBe(hex(dp.tradableId));
            expect(dr.itemCount).toBe((or as RegisterInfo).itemCount);
            expect(dp.legacy).toBe((op as ItemProductInfo).legacy);
          } else {
            expect(dp).toBeInstanceOf(FavProductInfo);
            expect(dr).toBeInstanceOf(AssetInfo);
            expect(favHex((dr as AssetInfo).asset)).toBe(
              favHex((or as AssetInfo).asset),
            );
          }
        });
      }),
    ));

  describe("strict decoding", () =>
    run(
      rejects([
        ...fakeNcgPrices("register price", (f) => side(0, 1, 1, f)),
        ...fakeNcgPrices("product price", (f) => side(0, 0, 1, f)),
        ["an extra key", () => withValues(base, { ...valuesOf(base), x: 1n })],
        ["missing c", () => tamper(base, "c", () => undefined)],
        ["missing r", () => tamper(base, "r", () => undefined)],
        ["c as text", () => tamper(base, "c", () => "false")],
        ["a of 21 bytes", () => tamper(base, "a", () => new Uint8Array(21))],
        ["empty list", r(() => [])],
        [
          "101 pairs",
          r(() =>
            Array.from({ length: 101 }, (_, i) => {
              const [pp, rr] = itemPair(i);
              return [pp.serialize(), rr.serialize()];
            }),
          ),
        ],
        ["a pair of 3", pairAt(0, (x) => [...(x as Value[]), null])],
        ["a pair of 1", pairAt(0, (x) => [(x as Value[])[0]])],
        ["a pair that is not a list", pairAt(0, () => "x")],
        ["sides swapped", pairAt(0, (x) => [...(x as Value[])].reverse())],
        ["an extra product element", side(0, 0, 8, () => "x")],
        ["an extra register element", side(0, 1, 5, () => "x")],
        ["an extra asset element", side(2, 1, 4, () => "x")],
        ["count '05'", side(1, 1, 4, () => "05")],
        ["count 0", side(1, 1, 4, () => "0")],
        ["count as integer", side(1, 1, 4, () => 5n)],
        ["NonFungible count 2", side(0, 1, 4, () => "2")],
        ["itemSubType by number", side(0, 0, 6, () => "6")],
        [
          "register price 0.5 NCG",
          side(0, 1, 1, () => encodeFungibleAssetValue(fav(NCG, "0.5"))),
        ],
        [
          "register price negative",
          side(2, 1, 1, () => encodeFungibleAssetValue(fav(NCG, -2))),
        ],
        [
          "product price negative",
          side(0, 0, 1, () => encodeFungibleAssetValue(fav(NCG, -1))),
        ],
        ["product avatar not a", side(0, 0, 3, () => sellerAvatar.toBytes())],
        ["register avatar not a", side(0, 1, 0, () => patronAddress.toBytes())],
        ["a different item registered", side(0, 1, 3, () => guid(9999))],
        ["type changed", side(1, 1, 2, () => "NonFungible")],
        [
          "an item product registered as an asset",
          pairAt(0, (x) => [(x as Value[])[0], assetRegister(1).serialize()]),
        ],
        [
          "an asset product registered as an item",
          pairAt(2, (x) => [(x as Value[])[0], itemRegister(3).serialize()]),
        ],
        [
          "the same product twice",
          r((l) => [...(l as Value[]), (l as Value[])[0]]),
        ],
      ]),
    ));
});
