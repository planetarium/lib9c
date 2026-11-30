import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { RedeemCode, uuidToGuidBytes } from "../../src/index.js";
import { bytes, expectRefused, roundTrip } from "./claims_decode_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const T = "redeem_code3";
const id = uuidToGuidBytes("2b0e6b8e-5c4f-4d1a-b5f7-0a9e8c3d2f11");
const code = "ef9b2e7e3c0f2a0c6a5b7d8e9f0a1b2c3d4e5f60718293a4b5c6d7e8f9011223";
const cases = () => [
  new RedeemCode({ id, code, avatarAddress }),
  new RedeemCode({ code: code.toUpperCase(), avatarAddress }),
];

const values = (entries: [string, Value][]) => new BencodexDictionary(entries);
const aa = avatarAddress.toBytes();

describe("RedeemCode", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, RedeemCode);
      expect(decoded.code).toBe(action.code);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect([...decoded.id]).toEqual([...action.id]);
    });

    test.each<[string, Value]>([
      [
        "an extra key",
        values([
          ["id", id],
          ["Code", code],
          ["AvatarAddress", aa],
          ["memo", "x"],
        ]),
      ],
      [
        "a missing id",
        values([
          ["Code", code],
          ["AvatarAddress", aa],
        ]),
      ],
      [
        "a missing Code",
        values([
          ["id", id],
          ["AvatarAddress", aa],
        ]),
      ],
      [
        "a lowercase key",
        values([
          ["id", id],
          ["code", code],
          ["AvatarAddress", aa],
        ]),
      ],
      [
        "a binary Code",
        values([
          ["id", id],
          ["Code", bytes(32)],
          ["AvatarAddress", aa],
        ]),
      ],
      ...[
        "",
        code.slice(2),
        `${code}00`,
        `0x${code.slice(2)}`,
        ` ${code.slice(1)}`,
        `${code.slice(0, 63)}g`,
        "Claim 1,000,000 NCG",
      ].map<[string, Value]>((c) => [
        `Code ${JSON.stringify(c)}`,
        values([
          ["id", id],
          ["Code", c],
          ["AvatarAddress", aa],
        ]),
      ]),
      [
        "a 21-byte address",
        values([
          ["id", id],
          ["Code", code],
          ["AvatarAddress", bytes(21)],
        ]),
      ],
      [
        "a text address",
        values([
          ["id", id],
          ["Code", code],
          ["AvatarAddress", avatarAddress.toHex()],
        ]),
      ],
      [
        "a 17-byte id",
        values([
          ["id", bytes(17)],
          ["Code", code],
          ["AvatarAddress", aa],
        ]),
      ],
      ["null", null],
    ])("refuses %s", (_name, v) => expectRefused(T, v));
  });
});
