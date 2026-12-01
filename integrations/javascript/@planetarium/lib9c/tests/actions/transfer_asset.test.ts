import { BencodexDictionary } from "@planetarium/bencodex";
import { encodeCurrency, encodeFungibleAssetValue } from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  MINTERLESS_NCG,
  NCG,
  TransferAsset,
  fav,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import {
  expectRefused,
  expectRoundTrip,
  expectSameAmount,
  valuesOf,
  withKey,
  withoutKey,
} from "./craft_helpers.js";
import { agentAddress, patronAddress } from "./fixtures.js";

describe("TransferAsset", () => {
  describe("odin", () => {
    runTests("valid case", [
      new TransferAsset({
        sender: agentAddress,
        recipient: agentAddress,
        amount: fav(NCG, 2),
      }),
    ]);
  });
  describe("heimdall", () => {
    runTests("valid case", [
      new TransferAsset({
        sender: agentAddress,
        recipient: agentAddress,
        amount: fav(MINTERLESS_NCG, 2),
      }),
    ]);
  });

  const cases = [
    new TransferAsset({
      sender: agentAddress,
      recipient: patronAddress,
      amount: fav(NCG, "0.01"),
    }),
    new TransferAsset({
      sender: agentAddress,
      recipient: patronAddress,
      amount: fav(CRYSTAL, "12.5"),
      memo: "a".repeat(80),
    }),
    new TransferAsset({
      sender: agentAddress,
      recipient: patronAddress,
      amount: fav(MINTERLESS_NCG, 100),
      memo: "\u{1F600}".repeat(40),
    }),
    new TransferAsset({
      sender: agentAddress,
      recipient: patronAddress,
      amount: fav(NCG, 1),
      memo: "",
    }),
  ];
  runTests("decode cases", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c]))("round-trips case %i", (_i, c) => {
      const decoded = expectRoundTrip(c, TransferAsset);
      expect(decoded.sender.toHex()).toBe(c.sender.toHex());
      expect(decoded.recipient.toHex()).toBe(c.recipient.toHex());
      expectSameAmount(decoded.amount, c.amount);
      expect(decoded.memo).toBe(c.memo);
    });

    test("has no id (lib9c's TransferAsset is an ActionBase)", () => {
      expect(valuesOf(cases[0]).has("id")).toBe(false);
    });

    test("ignores the deprecated id argument", () => {
      const withId = new TransferAsset({
        sender: agentAddress,
        recipient: patronAddress,
        amount: fav(NCG, 1),
        id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
      });
      const withoutId = new TransferAsset({
        sender: agentAddress,
        recipient: patronAddress,
        amount: fav(NCG, 1),
      });
      expect(valuesOf(withId).has("id")).toBe(false);
      expect(withId.serialize()).toEqual(withoutId.serialize());
    });

    const base = valuesOf(cases[1]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused("transfer_asset5", TransferAsset.decode, values);

    test("refuses an extra key", () => refuse(withKey(base, "x", "")));
    test("refuses an id", () =>
      refuse(
        withKey(
          base,
          "id",
          uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
        ),
      ));
    test.each(["sender", "recipient", "amount"])("refuses a missing %s", (k) =>
      refuse(withoutKey(base, k)),
    );
    test("refuses a memo longer than 80 code units", () =>
      refuse(withKey(base, "memo", "a".repeat(81))));
    test("refuses a memo of 41 astral characters (82 code units)", () =>
      refuse(withKey(base, "memo", "\u{1F600}".repeat(41))));
    test("refuses a memo as binary", () =>
      refuse(withKey(base, "memo", new Uint8Array([0x61]))));
    test("refuses a null memo", () => refuse(withKey(base, "memo", null)));
    test.each([0n, -1n])("refuses an amount of %s", (n) =>
      refuse(
        withKey(base, "amount", [encodeCurrency(NCG), n] as unknown as never),
      ),
    );
    test("refuses an amount with an extra element", () =>
      refuse(
        withKey(base, "amount", [
          ...(encodeFungibleAssetValue(fav(NCG, 1)) as unknown[]),
          0n,
        ] as never),
      ));
    test("refuses an amount as text", () =>
      refuse(withKey(base, "amount", [encodeCurrency(NCG), "100"] as never)));
    test("refuses a currency with an unknown key", () => {
      const currency = new BencodexDictionary([
        ...(encodeCurrency(NCG) as BencodexDictionary).entries(),
        ["decimals", 2n],
      ]);
      refuse(withKey(base, "amount", [currency, 100n]));
    });
    test("refuses NCG with its minter listed twice", () => {
      // Libplanet dedupes minters, so this is the real NCG on chain; shown as
      // "not NCG" it would mislead whoever confirms it.
      const minter = [...(NCG.minters ?? [])][0];
      const currency = new BencodexDictionary([
        ["ticker", "NCG"],
        ["decimalPlaces", new Uint8Array([2])],
        ["minters", [minter, minter]],
      ]);
      refuse(withKey(base, "amount", [currency, 100n]));
    });
    test.each(["sender", "recipient"])(
      "refuses a %s of the wrong length",
      (k) => refuse(withKey(base, k, new Uint8Array(19))),
    );
  });
});
