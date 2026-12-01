import { BencodexDictionary, encode } from "@planetarium/bencodex";
import { encodeCurrency, encodeFungibleAssetValue } from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import { expectIntText } from "../../src/decoding.js";
import {
  ActionDecodeError,
  CRYSTAL,
  GARAGE,
  MEAD,
  MINTERLESS_NCG,
  NCG,
  decodableTypeIds,
  decodeAction,
  decodeCurrency,
  decodeFungibleAssetValue,
  fav,
  isSameCurrency,
} from "../../src/index.js";

describe("decodeCurrency", () => {
  test.each([
    ["NCG", NCG],
    ["MINTERLESS_NCG", MINTERLESS_NCG],
    ["CRYSTAL", CRYSTAL],
    ["MEAD", MEAD],
    ["GARAGE", GARAGE],
  ])("%s round-trips", (_n, currency) => {
    expect(decodeCurrency(encodeCurrency(currency))).toEqual(currency);
  });

  test("an unknown key is refused", () => {
    const encoded = encodeCurrency(NCG) as BencodexDictionary;
    const tampered = new BencodexDictionary([
      ...encoded.entries(),
      ["decimals", 2n],
    ]);
    expect(() => decodeCurrency(tampered)).toThrow(ActionDecodeError);
  });

  const odinMinter = [...(NCG.minters ?? [])][0];
  const low = new Uint8Array(20).fill(0x01);
  const high = new Uint8Array(20).fill(0xfe);
  const withMinters = (minters: Uint8Array[] | null) =>
    new BencodexDictionary([
      ["ticker", "NCG"],
      ["decimalPlaces", new Uint8Array([2])],
      ["minters", minters],
    ]);

  // Libplanet reads minters into a set, so [A, A] is [A] (real NCG) on chain.
  test("a duplicate minter is refused", () => {
    expect(() => decodeCurrency(withMinters([odinMinter, odinMinter]))).toThrow(
      /duplicate minter/,
    );
    expect(() => decodeCurrency(withMinters([low, low, high]))).toThrow(
      ActionDecodeError,
    );
  });

  test("minters out of the canonical order are refused", () => {
    expect(() => decodeCurrency(withMinters([high, low]))).toThrow(/canonical/);
    expect(decodeCurrency(withMinters([low, high])).minters?.size).toBe(2);
  });

  test("an empty minter list is a currency distinct from no minter", () => {
    const empty = decodeCurrency(withMinters([]));
    const none = decodeCurrency(withMinters(null));
    expect(empty.minters?.size).toBe(0);
    expect(none.minters).toBeNull();
    expect(isSameCurrency(empty, none)).toBe(false);
  });
});

describe("decodeFungibleAssetValue", () => {
  test("round-trips", () => {
    const v = fav(CRYSTAL, "12.5");
    expect(decodeFungibleAssetValue(encodeFungibleAssetValue(v))).toEqual(v);
  });
  test("an extra list element is refused", () => {
    const v = encodeFungibleAssetValue(fav(NCG, 1)) as unknown[];
    expect(() => decodeFungibleAssetValue([...v, 0n] as never)).toThrow(
      ActionDecodeError,
    );
  });
});

describe("expectIntText", () => {
  test.each(["0", "12", "-3", "2147483647", "-2147483648"])("accepts %s", (t) =>
    expect(expectIntText(t, "x")).toBe(Number(t)),
  );
  test.each(["", " 1", "+1", "01", "-0", "1.0", "2147483648", "1e3"])(
    "refuses %j",
    (t) => expect(() => expectIntText(t, "x")).toThrow(ActionDecodeError),
  );
  test("refuses an integer value (int is text in lib9c)", () =>
    expect(() => expectIntText(1n, "x")).toThrow(ActionDecodeError));
});

describe("decodeAction", () => {
  test("refuses an unknown type_id", () => {
    const action = new BencodexDictionary([
      ["type_id", "no_such_action"],
      ["values", null],
    ]);
    expect(() => decodeAction(action)).toThrow(ActionDecodeError);
    expect(() => decodeAction(encode(action))).toThrow(ActionDecodeError);
    expect(decodableTypeIds()).not.toContain("no_such_action");
  });
  test("refuses an extra top-level key", () => {
    const action = new BencodexDictionary([
      ["type_id", "no_such_action"],
      ["values", null],
      ["extra", true],
    ]);
    expect(() => decodeAction(action)).toThrow(/unexpected key/);
  });
});
