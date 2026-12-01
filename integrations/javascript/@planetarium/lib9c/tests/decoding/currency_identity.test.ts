import { Buffer } from "buffer";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  MINTERLESS_NCG,
  NCG,
  isNcg,
  isSameCurrency,
} from "../../src/index.js";

const otherMinter = new Uint8Array(20).fill(0x01);

describe("isSameCurrency", () => {
  test("a currency equals itself and an equal copy", () => {
    expect(isSameCurrency(NCG, NCG)).toBe(true);
    expect(
      isSameCurrency(NCG, {
        ...NCG,
        minters: new Set([
          Buffer.from("47d082a115c63e7b58b1532d20e631538eafadde", "hex"),
        ]),
      }),
    ).toBe(true);
  });

  test.each([
    ["Odin NCG vs Heimdall NCG", NCG, MINTERLESS_NCG],
    ["NCG vs CRYSTAL", NCG, CRYSTAL],
    ["another minter", NCG, { ...NCG, minters: new Set([otherMinter]) }],
    ["other decimal places", NCG, { ...NCG, decimalPlaces: 0 }],
    ["total supply tracked", NCG, { ...NCG, totalSupplyTrackable: true }],
  ])("%s differ", (_name, a, b) => {
    expect(isSameCurrency(a, b)).toBe(false);
    expect(isSameCurrency(b, a)).toBe(false);
  });
});

describe("isNcg", () => {
  test("accepts the NCG of each network", () => {
    expect(isNcg(NCG)).toBe(true);
    expect(isNcg(MINTERLESS_NCG)).toBe(true);
  });

  test.each([
    ["another minter", { ...NCG, minters: new Set([otherMinter]) }],
    [
      "two minters",
      { ...NCG, minters: new Set([...(NCG.minters ?? []), otherMinter]) },
    ],
    ["other decimal places", { ...MINTERLESS_NCG, decimalPlaces: 18 }],
    ["CRYSTAL", CRYSTAL],
  ])("refuses %s", (_name, currency) => {
    expect(isNcg(currency)).toBe(false);
  });
});
