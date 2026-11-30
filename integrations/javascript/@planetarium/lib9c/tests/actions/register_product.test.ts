import type { Value } from "@planetarium/bencodex";
import { encodeFungibleAssetValue } from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  AssetInfo,
  CRYSTAL,
  MINTERLESS_NCG,
  NCG,
  RegisterInfo,
  RegisterProduct,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress, patronAddress } from "./fixtures.js";
import {
  type Check,
  assetRegister,
  csharpReadsFile,
  currencyWithUnknownKey,
  favHex,
  guid,
  hex,
  itemRegister,
  rejects,
  roundTrip,
  setAt,
  tamper,
  valuesOf,
  withValues,
} from "./market_common.js";

const cases = [
  () =>
    new RegisterProduct({
      avatarAddress,
      registerInfos: [itemRegister(1)],
      chargeAp: false,
    }),
  () =>
    new RegisterProduct({
      avatarAddress,
      registerInfos: [
        itemRegister(1),
        itemRegister(2, { type: "Fungible", count: 5 }),
        assetRegister(3),
      ],
      chargeAp: true,
    }),
  () =>
    new RegisterProduct({
      avatarAddress,
      registerInfos: [
        new AssetInfo({
          avatarAddress,
          price: fav(MINTERLESS_NCG, 1),
          asset: fav(CRYSTAL, "1.5"),
        }),
      ],
      chargeAp: false,
    }),
  () =>
    new RegisterProduct({
      avatarAddress,
      registerInfos: Array.from({ length: 100 }, (_, i) => itemRegister(i)),
      chargeAp: false,
    }),
];

const run = (checks: Check[]) => test.each(checks)("%s", (_name, f) => f());

const base = cases[1]();
const r = (f: (list: Value) => Value) => () => tamper(base, "r", f);
const info = (i: number, j: number, f: (v: Value) => Value) =>
  r((list) => setAt(list, i, (x) => setAt(x, j, f)));

describe("RegisterProduct", () => {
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
        expect(d.registerInfos.length).toBe(o.registerInfos.length);
        d.registerInfos.forEach((x, i) => {
          const y = o.registerInfos[i];
          expect(x.constructor).toBe(y.constructor);
          expect(favHex(x.price)).toBe(favHex(y.price));
          if (x instanceof RegisterInfo && y instanceof RegisterInfo) {
            expect(x.type).toBe(y.type);
            expect(x.itemCount).toBe(y.itemCount);
            expect(hex(x.tradableId)).toBe(hex(y.tradableId));
          }
          if (x instanceof AssetInfo && y instanceof AssetInfo) {
            expect(favHex(x.asset)).toBe(favHex(y.asset));
          }
        });
      }),
    ));

  describe("strict decoding", () =>
    run(
      rejects([
        ["an extra key", () => withValues(base, { ...valuesOf(base), x: 1n })],
        ["missing c", () => tamper(base, "c", () => undefined)],
        ["missing r", () => tamper(base, "r", () => undefined)],
        ["c as text", () => tamper(base, "c", () => "true")],
        ["a of 19 bytes", () => tamper(base, "a", () => new Uint8Array(19))],
        ["id of 15 bytes", () => tamper(base, "id", () => new Uint8Array(15))],
        ["empty list", r(() => [])],
        [
          "101 infos",
          r(() =>
            Array.from({ length: 101 }, (_, i) => itemRegister(i).serialize()),
          ),
        ],
        ["an extra info element", info(0, 5, () => "x")],
        ["an extra asset info element", info(2, 4, () => "x")],
        [
          "a missing info element",
          r((l) => setAt(l, 0, (x) => (x as Value[]).slice(0, 4))),
        ],
        ["an asset info typed as an item", info(2, 2, () => "NonFungible")],
        [
          "an asset info of 5 elements",
          r((l) => setAt(l, 2, (x) => [...(x as Value[]), "1"])),
        ],
        [
          "item type FungibleAssetValue",
          info(0, 2, () => "FungibleAssetValue"),
        ],
        ["type by number", info(0, 2, () => "2")],
        ["type lowercase", info(0, 2, () => "nonFungible")],
        ["type with space", info(0, 2, () => " NonFungible")],
        ["type as integer", info(0, 2, () => 2n)],
        ["count as integer", info(1, 4, () => 5n)],
        ["count ' 5'", info(1, 4, () => " 5")],
        ["count '05'", info(1, 4, () => "05")],
        ["count '+5'", info(1, 4, () => "+5")],
        ["count 0", info(1, 4, () => "0")],
        ["count -1", info(1, 4, () => "-1")],
        ["NonFungible count 2", info(0, 4, () => "2")],
        ["tradableId of 17 bytes", info(0, 3, () => new Uint8Array(17))],
        ["info avatar of 21 bytes", info(0, 0, () => new Uint8Array(21))],
        ["info avatar not a", info(0, 0, () => patronAddress.toBytes())],
        [
          "price negative",
          info(0, 1, () => encodeFungibleAssetValue(fav(NCG, -1))),
        ],
        ["price zero", info(0, 1, () => encodeFungibleAssetValue(fav(NCG, 0)))],
        [
          "price 0.5 NCG",
          info(0, 1, () => encodeFungibleAssetValue(fav(NCG, "0.5"))),
        ],
        [
          "price 1.5 NCG",
          info(0, 1, () => encodeFungibleAssetValue(fav(NCG, "1.5"))),
        ],
        [
          "price in CRYSTAL",
          info(0, 1, () => encodeFungibleAssetValue(fav(CRYSTAL, 10))),
        ],
        [
          "price with an extra element",
          info(0, 1, (p) => [...(p as Value[]), 0n]),
        ],
        [
          "price currency with an unknown key",
          info(0, 1, (p) => [currencyWithUnknownKey(), (p as Value[])[1]]),
        ],
        [
          "price raw value as text",
          info(0, 1, (p) => [(p as Value[])[0], "10100"]),
        ],
        [
          "asset zero",
          info(2, 3, () => encodeFungibleAssetValue(fav(CRYSTAL, 0))),
        ],
        [
          "asset below one unit",
          info(2, 3, () => encodeFungibleAssetValue(fav(CRYSTAL, "0.5"))),
        ],
        [
          "asset negative",
          info(2, 3, () => encodeFungibleAssetValue(fav(CRYSTAL, -1))),
        ],
        [
          "asset currency with an unknown key",
          info(2, 3, (p) => [currencyWithUnknownKey(), (p as Value[])[1]]),
        ],
        [
          "the same NonFungible item twice",
          r((l) => [...(l as Value[]), (l as Value[])[0]]),
        ],
        ["an info that is not a list", r((l) => setAt(l, 0, () => "x"))],
      ]),
    ));

  describe("allowed by design", () =>
    run(
      roundTrip(
        "case",
        [
          // The same material twice is fine: lib9c takes each count in turn.
          () =>
            new RegisterProduct({
              avatarAddress,
              registerInfos: [
                itemRegister(1, { type: "Fungible", count: 2 }),
                itemRegister(1, { type: "Fungible", count: 3 }),
              ],
              chargeAp: false,
            }),
          () =>
            new RegisterProduct({
              avatarAddress,
              registerInfos: [
                new RegisterInfo({
                  avatarAddress,
                  price: fav(NCG, 1),
                  type: "NonFungible",
                  tradableId: guid(7),
                  itemCount: 1,
                }),
              ],
              chargeAp: false,
            }),
        ],
        () => {},
      ),
    ));
});
