import type { Value } from "@planetarium/bencodex";
import { encodeFungibleAssetValue } from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  BuyProduct,
  CRYSTAL,
  FavProductInfo,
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
  setAt,
  tamper,
  valuesOf,
  withValues,
} from "./market_common.js";

const cases = [
  () =>
    new BuyProduct({
      avatarAddress,
      productInfos: [itemProduct(1)],
    }),
  () =>
    new BuyProduct({
      avatarAddress,
      productInfos: [
        itemProduct(1),
        itemProduct(2, { type: "Fungible" }),
        favProduct(3),
        itemProduct(4, { legacy: true }),
      ],
    }),
  () =>
    new BuyProduct({
      avatarAddress,
      productInfos: Array.from({ length: 20 }, (_, i) => itemProduct(i)),
    }),
];

const run = (checks: Check[]) => test.each(checks)("%s", (_name, f) => f());

const base = cases[1]();
const p = (f: (list: Value) => Value) => () => tamper(base, "p", f);
const info = (i: number, j: number, f: (v: Value) => Value) =>
  p((list) => setAt(list, i, (x) => setAt(x, j, f)));

describe("BuyProduct", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases.slice(0, -1));
    run(csharpReadsFile("largest case", cases.slice(-1)));
  });

  describe("round trip", () =>
    run(
      roundTrip("case", cases, (o, d) => {
        expect(d.avatarAddress.equals(o.avatarAddress)).toBe(true);
        expect(hex(d.id)).toBe(hex(o.id));
        expect(d.productInfos.length).toBe(o.productInfos.length);
        d.productInfos.forEach((x, i) => {
          const y = o.productInfos[i];
          expect(x.constructor).toBe(y.constructor);
          expect(hex(x.productId)).toBe(hex(y.productId));
          expect(favHex(x.price)).toBe(favHex(y.price));
          expect(x.agentAddress.equals(y.agentAddress)).toBe(true);
          expect(x.avatarAddress.equals(y.avatarAddress)).toBe(true);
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
        [
          "a c key (buy has none)",
          () => withValues(base, { ...valuesOf(base), c: false }),
        ],
        ["missing p", () => tamper(base, "p", () => undefined)],
        ["missing a", () => tamper(base, "a", () => undefined)],
        ["missing id", () => tamper(base, "id", () => undefined)],
        ["a as text", () => tamper(base, "a", () => "0xabc")],
        ["id of 17 bytes", () => tamper(base, "id", () => new Uint8Array(17))],
        ["empty list", p(() => [])],
        [
          "21 products",
          p(() =>
            Array.from({ length: 21 }, (_, i) => itemProduct(i).serialize()),
          ),
        ],
        ["an extra item info element", info(0, 8, () => "x")],
        [
          "a missing item info element",
          p((l) => setAt(l, 0, (x) => (x as Value[]).slice(0, 7))),
        ],
        ["an extra fav info element", info(2, 5, () => false)],
        [
          "an item info typed FungibleAssetValue",
          info(0, 4, () => "FungibleAssetValue"),
        ],
        ["a fav info typed as an item", info(2, 4, () => "NonFungible")],
        ["type by number", info(0, 4, () => "2")],
        ["type joined", info(0, 4, () => "Fungible, NonFungible")],
        ["itemSubType unknown", info(0, 6, () => "Sword")],
        ["itemSubType by number", info(0, 6, () => "6")],
        ["itemSubType lowercase", info(0, 6, () => "weapon")],
        ["legacy as text", info(0, 5, () => "false")],
        ["legacy as integer", info(0, 5, () => 0n)],
        ["productId of 15 bytes", info(0, 0, () => new Uint8Array(15))],
        ["tradableId as text", info(0, 7, () => "id")],
        ["agent of 19 bytes", info(0, 2, () => new Uint8Array(19))],
        ["seller avatar of 21 bytes", info(2, 3, () => new Uint8Array(21))],
        ["buying from oneself", info(0, 3, () => avatarAddress.toBytes())],
        [
          "price negative",
          info(0, 1, () => encodeFungibleAssetValue(fav(NCG, -1))),
        ],
        ["price zero", info(2, 1, () => encodeFungibleAssetValue(fav(NCG, 0)))],
        [
          "price in CRYSTAL",
          info(0, 1, () => encodeFungibleAssetValue(fav(CRYSTAL, 10))),
        ],
        [
          "price currency with an unknown key",
          info(0, 1, (x) => [currencyWithUnknownKey(), (x as Value[])[1]]),
        ],
        [
          "price with an extra element",
          info(0, 1, (x) => [...(x as Value[]), 0n]),
        ],
        [
          "the same product twice",
          p((l) => [...(l as Value[]), (l as Value[])[2]]),
        ],
        ["a product that is not a list", p((l) => setAt(l, 1, () => null))],
      ]),
    ));
});
