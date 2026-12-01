import { describe, expect, test } from "vitest";
import { Grinding, uuidToGuidBytes } from "../../src/index.js";

import { runTests } from "./common.js";
import {
  expectRefused,
  expectRoundTrip,
  hex,
  valuesOf,
  withKey,
  withoutKey,
} from "./craft_helpers.js";
import { avatarAddress } from "./fixtures.js";

describe("Grinding", () => {
  describe("grinding", () => {
    runTests("valid case", [
      new Grinding({
        id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
        avatarAddress,
        equipmentIds: [
          uuidToGuidBytes("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
          uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
        ],
        chargeAp: false,
      }),
    ]);
  });

  describe("AP charge", () => {
    runTests("valid case", [
      new Grinding({
        id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
        avatarAddress,
        equipmentIds: [
          uuidToGuidBytes("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
          uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
        ],
        chargeAp: true,
      }),
    ]);
  });

  const cases = [
    new Grinding({
      id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
      avatarAddress,
      equipmentIds: [],
      chargeAp: false,
    }),
    new Grinding({
      id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
      avatarAddress,
      equipmentIds: [
        uuidToGuidBytes("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
        uuidToGuidBytes("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
      ],
      chargeAp: true,
    }),
  ];
  runTests("decode cases", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c]))("round-trips case %i", (_i, c) => {
      const decoded = expectRoundTrip(c, Grinding);
      expect(decoded.avatarAddress.toHex()).toBe(c.avatarAddress.toHex());
      expect(decoded.equipmentIds.map(hex)).toEqual(c.equipmentIds.map(hex));
      expect(decoded.chargeAp).toBe(c.chargeAp);
    });

    const base = valuesOf(cases[1]);
    const refuse = (values: ReturnType<typeof valuesOf>) =>
      expectRefused("grinding2", Grinding.decode, values);
    const guid = (u: string) => uuidToGuidBytes(u);

    test("refuses an extra key", () => refuse(withKey(base, "x", true)));
    test.each(["id", "a", "e", "c"])("refuses a missing %s", (k) =>
      refuse(withoutKey(base, k)),
    );
    test("refuses c as text", () => refuse(withKey(base, "c", "true")));
    test("refuses e as a single guid", () =>
      refuse(withKey(base, "e", guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"))));
    test("refuses an equipment id of the wrong length", () =>
      refuse(withKey(base, "e", [new Uint8Array(15)])));
    test("refuses an equipment id as text", () =>
      refuse(withKey(base, "e", ["aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"])));
    test("refuses a repeated equipment id", () =>
      refuse(
        withKey(base, "e", [
          guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
          guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
        ]),
      ));
    test("refuses an address of the wrong length", () =>
      refuse(withKey(base, "a", new Uint8Array(19))));
  });
});
