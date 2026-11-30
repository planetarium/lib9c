import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { ClaimGifts, uuidToGuidBytes } from "../../src/index.js";
import { bytes, expectRefused, roundTrip } from "./claims_decode_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const T = "claim_gifts";
const id = uuidToGuidBytes("9f4c7bd4-62bb-4cc5-9a14-8d1f6b0f8a3e");
const cases = () => [
  new ClaimGifts({ id, avatarAddress, giftId: 1 }),
  new ClaimGifts({ id, avatarAddress, giftId: 0 }),
  new ClaimGifts({ id, avatarAddress, giftId: 2147483647 }),
  new ClaimGifts({ avatarAddress, giftId: -1 }),
];

const values = (entries: [string, Value][]) => new BencodexDictionary(entries);
const aa = avatarAddress.toBytes();

describe("ClaimGifts", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, ClaimGifts);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.giftId).toBe(action.giftId);
      expect([...decoded.id]).toEqual([...action.id]);
    });

    test.each<[string, Value]>([
      [
        "an extra key",
        values([
          ["id", id],
          ["aa", aa],
          ["gi", "1"],
          ["x", "1"],
        ]),
      ],
      [
        "a missing id",
        values([
          ["aa", aa],
          ["gi", "1"],
        ]),
      ],
      [
        "a missing gi",
        values([
          ["id", id],
          ["aa", aa],
        ]),
      ],
      [
        "a missing aa",
        values([
          ["id", id],
          ["gi", "1"],
        ]),
      ],
      [
        "an integer gi",
        values([
          ["id", id],
          ["aa", aa],
          ["gi", 1n],
        ]),
      ],
      ...[" 1", "01", "+1", "1 ", "-0", "", "1.0", "2147483648"].map<
        [string, Value]
      >((gi) => [
        `gi ${JSON.stringify(gi)}`,
        values([
          ["id", id],
          ["aa", aa],
          ["gi", gi],
        ]),
      ]),
      [
        "a 19-byte address",
        values([
          ["id", id],
          ["aa", bytes(19)],
          ["gi", "1"],
        ]),
      ],
      [
        "a text address",
        values([
          ["id", id],
          ["aa", avatarAddress.toHex()],
          ["gi", "1"],
        ]),
      ],
      [
        "a 15-byte id",
        values([
          ["id", bytes(15)],
          ["aa", aa],
          ["gi", "1"],
        ]),
      ],
      [
        "a text id",
        values([
          ["id", "id"],
          ["aa", aa],
          ["gi", "1"],
        ]),
      ],
      ["null", null],
      ["a list", [id, aa, "1"]],
    ])("refuses %s", (_name, v) => expectRefused(T, v));
  });
});
