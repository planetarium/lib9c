import { Buffer } from "buffer";
import {
  BencodexDictionary,
  type Dictionary,
  type Value,
  encode,
} from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { decodeActionWith } from "../../src/decode_action.js";
import {
  ActionDecodeError,
  NCG,
  TransferAsset,
  decodeAction,
  decodeCurrency,
  fav,
} from "../../src/index.js";
import { agentAddress, patronAddress } from "../actions/fixtures.js";

const action = new TransferAsset({
  sender: agentAddress,
  recipient: patronAddress,
  amount: fav(NCG, 2),
  memo: "hello",
});
const bytes = action.serialize();
const text = Buffer.from(bytes).toString("latin1");

/** `bytes` with `from` (latin1, so one char per byte) replaced by `to`. */
function patched(from: string, to: string): Uint8Array {
  expect(text).toContain(from);
  return new Uint8Array(Buffer.from(text.replace(from, to), "latin1"));
}

const BOM = "\xef\xbb\xbf";

describe("decodeAction on bytes", () => {
  test("the canonical bytes are accepted", () => {
    const decoded = decodeAction(bytes) as TransferAsset;
    expect(decoded.memo).toBe("hello");
  });

  // Each of these decodes to a Bencodex value equal to the canonical one, so
  // only a byte for byte comparison tells them apart.
  test.each([
    ["a BOM in the memo", "u5:hello", `u8:${BOM}hello`],
    ["a BOM in the memo key", "u4:memo", `u7:${BOM}memo`],
    ["a BOM in the ticker", "u3:NCG", `u6:${BOM}NCG`],
    [
      "a BOM in the type_id",
      "u15:transfer_asset5",
      `u18:${BOM}transfer_asset5`,
    ],
    ["a leading zero in an integer", "i200e", "i0200e"],
    ["a leading zero in a length", "u5:hello", "u005:hello"],
    ["malformed UTF-8", "u5:hello", "u5:hel\xff\xfe"],
  ])("%s is refused", (_name, from, to) => {
    expect(() => decodeAction(patched(from, to))).toThrow(ActionDecodeError);
  });

  test.each([
    ["empty input", new Uint8Array()],
    ["truncated input", bytes.subarray(0, bytes.length - 1)],
    ["trailing bytes", new Uint8Array([...bytes, 0x6e])],
    ["not Bencodex", new Uint8Array(Buffer.from("hello"))],
  ])("%s is refused as an ActionDecodeError", (_name, input) => {
    expect(() => decodeAction(input)).toThrow(ActionDecodeError);
  });

  test("dictionary keys out of order are refused", () => {
    // `type_id` and `values` swapped.
    const values = encode(action.bencode()).subarray(
      text.indexOf("u6:values") + "u6:values".length,
      bytes.length - 1,
    );
    const swapped = new Uint8Array([
      ...Buffer.from("du6:values", "latin1"),
      ...values,
      ...Buffer.from("u7:type_idu15:transfer_asset5e", "latin1"),
    ]);
    expect(() => decodeAction(swapped)).toThrow(ActionDecodeError);
  });
});

describe("the re-encoding guard", () => {
  // A decoder that ignores a key it does not know. Every real decoder refuses
  // it on its own; this one checks that `decodeAction` would still refuse an
  // input its decoder did not fully understand.
  const lax = {
    transfer_asset5: (values: Value) =>
      TransferAsset.decode(
        new BencodexDictionary(
          [...(values as Dictionary).entries()].filter(([k]) => k !== "extra"),
        ),
      ),
  };
  const withExtra = new BencodexDictionary([
    ["type_id", "transfer_asset5"],
    [
      "values",
      new BencodexDictionary([
        ...((action.bencode() as Dictionary).get("values") as Dictionary),
        ["extra", "x"],
      ]),
    ],
  ]);

  test("a lax decoder still decodes the canonical form", () => {
    expect(decodeActionWith(lax, bytes)).toBeInstanceOf(TransferAsset);
    expect(decodeActionWith(lax, action.bencode())).toBeInstanceOf(
      TransferAsset,
    );
  });
  test("refuses what a lax decoder ignored, as a value", () => {
    expect(() => decodeActionWith(lax, withExtra)).toThrow(/canonical form/);
  });
  test("refuses what a lax decoder ignored, as bytes", () => {
    expect(() => decodeActionWith(lax, encode(withExtra))).toThrow(
      /canonical form/,
    );
  });
  test("wraps an error that is not an ActionDecodeError", () => {
    const broken = {
      transfer_asset5: () => {
        throw new TypeError("boom");
      },
    };
    expect(() => decodeActionWith(broken, bytes)).toThrow(ActionDecodeError);
  });
});

describe("decodeCurrency", () => {
  test("a maximum supply without totalSupplyTrackable is an ActionDecodeError", () => {
    const currency = new BencodexDictionary([
      ["ticker", "X"],
      ["decimalPlaces", new Uint8Array([2])],
      ["minters", null],
      ["maximumSupplyMajor", 1n],
      ["maximumSupplyMinor", 0n],
    ]);
    expect(() => decodeCurrency(currency)).toThrow(ActionDecodeError);
    const tracked = new BencodexDictionary([
      ...currency.entries(),
      ["totalSupplyTrackable", true],
    ]);
    expect(decodeCurrency(tracked).maximumSupply).toEqual({
      major: 1n,
      minor: 0n,
    });
  });
});
