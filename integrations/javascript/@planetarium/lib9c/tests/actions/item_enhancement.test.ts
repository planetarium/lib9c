import { describe, expect, test } from "vitest";
import { ItemEnhancement, uuidToGuidBytes } from "../../src/index.js";
import { runTests } from "./common.js";
import {
  NON_CANONICAL_INT_TEXTS,
  expectRefused,
  expectRoundTrip,
  hex,
  valuesOf,
  withKey,
  withoutKey,
} from "./craft_helpers.js";
import { avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const itemId = uuidToGuidBytes("11111111-2222-3333-4444-555555555555");
const matA = uuidToGuidBytes("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
const matB = uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

const cases = [
  // Everything, as lib9c writes it.
  new ItemEnhancement({
    id,
    avatarAddress,
    itemId,
    materialIds: [matA, matB],
    slotIndex: 1,
    hammers: [
      [600301, 2],
      [600302, 1],
    ],
  }),
  // No optional key, no material.
  new ItemEnhancement({ id, avatarAddress, itemId, materialIds: [] }),
  // slotIndex only.
  new ItemEnhancement({
    id,
    avatarAddress,
    itemId,
    materialIds: [matA],
    slotIndex: 0,
  }),
  // hammers only.
  new ItemEnhancement({
    id,
    avatarAddress,
    itemId,
    materialIds: [],
    hammers: [[600308, 2147483647]],
  }),
];

describe("ItemEnhancement", () => {
  runTests("valid case", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c]))("round-trips case %i", (_i, c) => {
      const decoded = expectRoundTrip(c, ItemEnhancement);
      expect(decoded.avatarAddress.toHex()).toBe(c.avatarAddress.toHex());
      expect(hex(decoded.itemId)).toBe(hex(c.itemId));
      expect(decoded.materialIds.map(hex)).toEqual(c.materialIds.map(hex));
      expect(decoded.slotIndex).toBe(c.slotIndex);
      expect(decoded.hammers).toEqual(c.hammers);
    });

    test("optional keys are left out when absent", () => {
      const v = valuesOf(cases[1]);
      expect(v.has("slotIndex")).toBe(false);
      expect(v.has("hammers")).toBe(false);
    });

    const base = valuesOf(cases[0]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused("item_enhancement14", ItemEnhancement.decode, values);

    test("refuses an extra key", () => refuse(withKey(base, "x", "1")));
    test.each(["id", "itemId", "materialIds", "avatarAddress"])(
      "refuses a missing %s",
      (k) => refuse(withoutKey(base, k)),
    );
    test("refuses slotIndex as an integer", () =>
      refuse(withKey(base, "slotIndex", 1n)));
    test.each(NON_CANONICAL_INT_TEXTS)("refuses slotIndex %j", (t) =>
      refuse(withKey(base, "slotIndex", t)),
    );
    test("refuses slotIndex beyond int32", () =>
      refuse(withKey(base, "slotIndex", "2147483648")));
    test("refuses slotIndex as null", () =>
      refuse(withKey(base, "slotIndex", null)));
    test("refuses an empty hammers list", () =>
      refuse(withKey(base, "hammers", [])));
    test("refuses hammers as a dictionary", () =>
      refuse(withKey(base, "hammers", valuesOf(cases[1]))));
    test("refuses a hammer pair with an extra element", () =>
      refuse(withKey(base, "hammers", [[600301n, 1n, 0n]])));
    test("refuses a hammer pair with one element", () =>
      refuse(withKey(base, "hammers", [[600301n]])));
    test("refuses a hammer id as text", () =>
      refuse(withKey(base, "hammers", [["600301", 1n]])));
    test("refuses a hammer count as text", () =>
      refuse(withKey(base, "hammers", [[600301n, "1"]])));
    test.each([0n, -1n, 2147483648n])("refuses a hammer count of %s", (n) =>
      refuse(withKey(base, "hammers", [[600301n, n]])),
    );
    test("refuses a hammer id beyond int32", () =>
      refuse(withKey(base, "hammers", [[2147483648n, 1n]])));
    test("refuses a repeated hammer id", () =>
      refuse(
        withKey(base, "hammers", [
          [600301n, 1n],
          [600301n, 2n],
        ]),
      ));
    test("refuses a repeated material id", () =>
      refuse(withKey(base, "materialIds", [matA, matB, matA])));
    test("refuses a material id of the wrong length", () =>
      refuse(withKey(base, "materialIds", [new Uint8Array(15)])));
    test("refuses an itemId of the wrong length", () =>
      refuse(withKey(base, "itemId", new Uint8Array(17))));
    test("refuses an avatarAddress of the wrong length", () =>
      refuse(withKey(base, "avatarAddress", new Uint8Array(19))));
  });
});
