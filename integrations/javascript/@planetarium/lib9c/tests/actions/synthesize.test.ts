import { Buffer } from "buffer";
import type { Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  SYNTHESIZE_ITEM_SUB_TYPES,
  Synthesize,
  uuidToGuidBytes,
} from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  bytes,
  expectRefused,
  gameActionRefusals,
  hex,
  int32IntegerRefusals,
  roundTrip,
  valuesOf,
  withKey,
} from "./growth_decode_helpers.js";

const T = "synthesize";
const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const g = uuidToGuidBytes;

// Ascending in .NET Guid.CompareTo order (= canonical string order), which
// differs from the raw Guid.ToByteArray() byte order for these ids.
const ordered = [
  "00000000-0000-0000-0000-000000000001",
  "00000000-0000-0000-0100-000000000000",
  "00000000-0001-0000-0000-000000000000",
  "00000000-0100-0000-0000-000000000000",
  "00000001-0000-0000-0000-000000000000",
  "01000000-0000-0000-0000-000000000000",
  "80000000-0000-0000-0000-000000000000",
  "ffffffff-0000-0000-0000-000000000000",
];

const cases = () => [
  new Synthesize({
    id,
    avatarAddress,
    materialIds: [g("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")],
    chargeAp: false,
    materialGradeId: 1,
    materialItemSubTypeId: SYNTHESIZE_ITEM_SUB_TYPES.Aura,
  }),
  new Synthesize({
    id,
    avatarAddress,
    materialIds: [...ordered].reverse().map(g),
    chargeAp: true,
    materialGradeId: 9,
    materialItemSubTypeId: SYNTHESIZE_ITEM_SUB_TYPES.Grimoire,
  }),
  new Synthesize({
    avatarAddress,
    materialIds: [
      g("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
      g("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
    ],
    chargeAp: false,
    materialGradeId: 4,
    materialItemSubTypeId: SYNTHESIZE_ITEM_SUB_TYPES.FullCostume,
  }),
];

describe("Synthesize", () => {
  runTests("valid case", cases());

  test("sorts materials by .NET Guid order", () => {
    expect(cases()[1].materialIds.map(hex)).toEqual(ordered.map(g).map(hex));
  });

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, Synthesize);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.materialIds.map(hex)).toEqual(action.materialIds.map(hex));
      expect(decoded.chargeAp).toBe(action.chargeAp);
      expect(decoded.materialGradeId).toBe(action.materialGradeId);
      expect(decoded.materialItemSubTypeId).toBe(action.materialItemSubTypeId);
      expect(hex(decoded.id)).toBe(hex(action.id));
    });

    const base = valuesOf(cases()[1]);
    gameActionRefusals(T, base, "a");
    int32IntegerRefusals(T, base, "g");
    int32IntegerRefusals(T, base, "i");

    const a = g("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    const b = g("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    const rawByteOrder = ordered
      .map(g)
      .sort((x, y) => Buffer.compare(Buffer.from(x), Buffer.from(y)));
    test.each<[string, Value]>([
      ["an empty material list", []],
      ["a repeated material", [a, a]],
      ["a repeated material among others", [a, b, b]],
      ["materials in descending order", [b, a]],
      ["materials in raw byte order", rawByteOrder],
      ["a 15-byte material", [bytes(15)]],
      ["a 17-byte material", [bytes(17)]],
      ["a text material", ["aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"]],
      ["a nested material list", [[a]]],
      ["a dictionary of materials", withKey(base, "x", 1n)],
      ["materials as one binary", a],
      ["materials as null", null],
    ])("refuses %s", (_name, m) => expectRefused(T, withKey(base, "m", m)));

    test.each<[string, Value]>([
      ["chargeAp as an integer", 1n],
      ["chargeAp as text", "true"],
      ["chargeAp as null", null],
    ])("refuses %s", (_name, c) => expectRefused(T, withKey(base, "c", c)));

    test.each([0n, -1n, 10n, 100n])("refuses grade %s", (grade) =>
      expectRefused(T, withKey(base, "g", grade)),
    );
    test.each([0n, 5n, 6n, 18n, 21n, -19n])("refuses item sub type %s", (i) =>
      expectRefused(T, withKey(base, "i", i)),
    );
  });
});
