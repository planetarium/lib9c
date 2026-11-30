import {
  BencodexDictionary,
  type Value,
  areValuesEqual,
} from "@planetarium/bencodex";
import { encodeCurrency, encodeFungibleAssetValue } from "@planetarium/tx";
import { Decimal } from "decimal.js";
import { describe, expect, test } from "vitest";
import {
  DelegateValidator,
  GUILD_GOLD,
  MINTERLESS_NCG,
  NCG,
  fav,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { expectRefused, roundTrip } from "./guild_decode_helpers.js";

Decimal.set({ toExpPos: 900000000000000 });

const T = "delegate_validator";
const cases = () => [
  new DelegateValidator({ amount: fav(GUILD_GOLD, 1) }),
  new DelegateValidator({ amount: fav(GUILD_GOLD, "0.000000000000000001") }),
  new DelegateValidator({ amount: fav(GUILD_GOLD, 10n ** 12n) }),
];
const ggDict = () => encodeCurrency(GUILD_GOLD) as BencodexDictionary;
const favValue = (currency: Value, raw: Value): Value => [currency, raw];

describe("DelegateValidator", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, DelegateValidator);
      expect(decoded.amount).toEqual(action.amount);
    });

    test("GUILD_GOLD is Uncapped(GUILD_GOLD, 18, null)", () => {
      const expected = new BencodexDictionary([
        ["ticker", "GUILD_GOLD"],
        ["decimalPlaces", new Uint8Array([18])],
        ["minters", null],
        ["totalSupplyTrackable", true],
      ]);
      expect(areValuesEqual(ggDict(), expected)).toBe(true);
    });

    const good = encodeFungibleAssetValue(fav(GUILD_GOLD, 1));
    test.each<[string, Value]>([
      ["bare FAV, not wrapped", good],
      ["empty list", []],
      ["extra list element", [good, 0n]],
      ["dictionary", new BencodexDictionary([["fav", good]])],
      ["null", null],
      ["zero amount", [favValue(ggDict(), 0n)]],
      ["negative amount", [favValue(ggDict(), -1n)]],
      ["amount as text", [favValue(ggDict(), "1")]],
      ["extra FAV element", [[ggDict(), 1n, 0n]]],
      ["NCG", [encodeFungibleAssetValue(fav(NCG, 1))]],
      ["minterless NCG", [encodeFungibleAssetValue(fav(MINTERLESS_NCG, 1))]],
      [
        "GUILD_GOLD without totalSupplyTrackable",
        [
          encodeFungibleAssetValue(
            fav({ ...GUILD_GOLD, totalSupplyTrackable: false }, 1),
          ),
        ],
      ],
      [
        "GUILD_GOLD with 2 decimal places",
        [encodeFungibleAssetValue(fav({ ...GUILD_GOLD, decimalPlaces: 2 }, 1))],
      ],
      [
        "GUILD_GOLD with a minter",
        [
          encodeFungibleAssetValue(
            fav({ ...GUILD_GOLD, minters: new Set([new Uint8Array(20)]) }, 1),
          ),
        ],
      ],
      [
        "GUILD_GOLD with a maximum supply",
        [
          encodeFungibleAssetValue(
            fav({ ...GUILD_GOLD, maximumSupply: { major: 1n, minor: 0n } }, 1),
          ),
        ],
      ],
      [
        "currency with an unknown key",
        [
          favValue(
            new BencodexDictionary([...ggDict().entries(), ["x", true]]),
            1n,
          ),
        ],
      ],
      [
        "currency with the legacy decimals key",
        [
          favValue(
            new BencodexDictionary([...ggDict().entries(), ["decimals", 18n]]),
            1n,
          ),
        ],
      ],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
