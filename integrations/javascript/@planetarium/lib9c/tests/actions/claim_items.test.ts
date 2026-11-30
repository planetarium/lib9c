import { Address } from "@planetarium/account";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
} from "@planetarium/bencodex";
import {
  type Currency,
  encodeCurrency,
  encodeFungibleAssetValue,
} from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  ClaimItems,
  type ClaimItemsArgs,
  fav,
  uuidToGuidBytes,
} from "../../src/index.js";
import { bytes, expectRefused, roundTrip } from "./claims_decode_helpers.js";
import { runTests } from "./common.js";
import { agentAddress, avatarAddress } from "./fixtures.js";

const T = "claim_items";
const id = uuidToGuidBytes("5d3a1f0e-8b7c-4e2a-9f61-3c4b5a6d7e8f");

const FAV_CRYSTAL: Currency = {
  ticker: "FAV__CRYSTAL",
  decimalPlaces: 18,
  minters: null,
  maximumSupply: null,
  totalSupplyTrackable: false,
};
const ITEM_NT: Currency = {
  ticker: "Item_NT_500000",
  decimalPlaces: 0,
  minters: null,
  maximumSupply: null,
  totalSupplyTrackable: false,
};

const make = (args: Omit<ClaimItemsArgs, "id">) =>
  new ClaimItems({ id, ...args });

const cases = () => [
  make({ claimData: [[agentAddress, [fav(FAV_CRYSTAL, 1)]]] }),
  make({
    claimData: [[agentAddress, [fav(FAV_CRYSTAL, 1)]]],
    memo: "memo",
  }),
  make({
    claimData: [
      [avatarAddress, [fav(FAV_CRYSTAL, "0.5"), fav(ITEM_NT, 3)]],
      [agentAddress, []],
      [avatarAddress, [fav(ITEM_NT, 1)]],
    ],
    memo: '{"season_pass":{"n":[1],"p":[],"l":0}}',
  }),
  make({ claimData: [] }),
  make({
    claimData: Array.from({ length: 100 }, (_, i) => [
      Address.fromBytes(bytes(20, i)),
      [fav(ITEM_NT, 1)],
    ]),
  }),
  // An empty memo is omitted, as lib9c does.
  new ClaimItems({ claimData: [[avatarAddress, [fav(ITEM_NT, 1)]]], memo: "" }),
];

const aa = avatarAddress.toBytes();
const one = encodeFungibleAssetValue(fav(ITEM_NT, 1));
const withCd = (cd: Value, extra: [string, Value][] = []) =>
  new BencodexDictionary([["id", id], ["cd", cd], ...extra]);
const currencyWith = (extra: [string, Value]) =>
  new BencodexDictionary([...(encodeCurrency(ITEM_NT) as Dictionary), extra]);

describe("ClaimItems", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, ClaimItems);
      expect([...decoded.id]).toEqual([...action.id]);
      expect(decoded.memo).toBe(action.memo);
      expect(decoded.claimData.length).toBe(action.claimData.length);
      decoded.claimData.forEach(([address, amounts], i) => {
        expect(address.equals(action.claimData[i][0])).toBe(true);
        expect(amounts).toEqual(action.claimData[i][1]);
      });
    });

    test.each<[string, Value]>([
      ["an extra key", withCd([[aa, [one]]], [["x", 1n]])],
      ["a missing id", new BencodexDictionary([["cd", [[aa, [one]]]]])],
      ["a missing cd", new BencodexDictionary([["id", id]])],
      [
        "memo without cd",
        new BencodexDictionary([
          ["id", id],
          ["m", "memo"],
        ]),
      ],
      ["an empty memo", withCd([[aa, [one]]], [["m", ""]])],
      ["a binary memo", withCd([[aa, [one]]], [["m", bytes(4)]])],
      ["a null memo", withCd([[aa, [one]]], [["m", null]])],
      ["a dictionary cd", withCd(new BencodexDictionary([]))],
      ["a null cd", withCd(null)],
      [
        "101 entries",
        withCd(Array.from({ length: 101 }, () => [aa, [one]] as Value)),
      ],
      ["an entry with an extra element", withCd([[aa, [one], "x"]])],
      ["an entry without amounts", withCd([[aa]])],
      ["a null amount list", withCd([[aa, null]])],
      ["a bare amount", withCd([[aa, one]])],
      ["a 19-byte address", withCd([[bytes(19), [one]]])],
      ["a text address", withCd([[avatarAddress.toHex(), [one]]])],
      [
        "a zero amount",
        withCd([[aa, [encodeFungibleAssetValue(fav(ITEM_NT, 0))]]]),
      ],
      [
        "a negative amount",
        withCd([[aa, [encodeFungibleAssetValue(fav(ITEM_NT, -1))]]]),
      ],
      ["a text raw value", withCd([[aa, [[encodeCurrency(ITEM_NT), "1"]]]])],
      [
        "an amount with an extra element",
        withCd([[aa, [[encodeCurrency(ITEM_NT), 1n, 0n]]]]),
      ],
      [
        "a currency with an unknown key",
        withCd([[aa, [[currencyWith(["x", 1n]), 1n]]]]),
      ],
      [
        "a currency with the legacy decimals key",
        withCd([[aa, [[currencyWith(["decimals", 0n]), 1n]]]]),
      ],
      [
        "a currency with a 2-byte decimalPlaces",
        withCd([
          [
            aa,
            [
              [
                new BencodexDictionary([
                  ["decimalPlaces", new Uint8Array([0, 0])],
                  ["minters", null],
                  ["ticker", "Item_NT_500000"],
                ]),
                1n,
              ],
            ],
          ],
        ]),
      ],
      [
        "a 15-byte id",
        new BencodexDictionary([
          ["id", bytes(15)],
          ["cd", [[aa, [one]]]],
        ]),
      ],
      ["null", null],
      ["a list", [id, [[aa, [one]]]]],
    ])("refuses %s", (_name, v) => expectRefused(T, v));
  });
});
