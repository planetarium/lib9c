import type { Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { Stake } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  actionWith,
  expectRejected,
  expectRoundTrip,
  hex,
  valuesOf,
  withKeys,
} from "./garage_decode_helpers.js";

const cases = [
  new Stake({
    amount: 1n,
    avatarAddress: avatarAddress,
  }),
  new Stake({
    amount: 1n,
    avatarAddress: null,
  }),
  new Stake({
    amount: 0n,
    avatarAddress: null,
  }),
  new Stake({
    amount: 10n ** 30n,
    avatarAddress: avatarAddress,
  }),
];

describe("Stake", () => {
  runTests("valid case", cases);

  describe("decode", () => {
    test.each(cases.map((c, i) => [i, c] as const))(
      "round-trips case %i",
      (_i, action) => {
        const decoded = expectRoundTrip(action);
        expect(hex(decoded.id)).toBe(hex(action.id));
        expect(decoded.amount).toBe(action.amount);
        expect(decoded.avatarAddress?.toHex()).toBe(
          action.avatarAddress?.toHex(),
        );
      },
    );

    const withAvatar = valuesOf(cases[0]);
    const withoutAvatar = valuesOf(cases[1]);
    const bad = (values: Value) => expectRejected(actionWith("stake3", values));

    test("refuses an extra key", () => {
      bad(withKeys(withAvatar, { extra: 1n }));
      bad(withKeys(withoutAvatar, { extra: 1n }));
    });
    test("refuses a missing am or id", () => {
      bad(withKeys(withAvatar, { am: undefined }));
      bad(withKeys(withoutAvatar, { id: undefined }));
    });
    test("refuses am written as text", () =>
      bad(withKeys(withAvatar, { am: "1" })));
    test("refuses a negative am", () => bad(withKeys(withAvatar, { am: -1n })));
    test("refuses a null or malformed saa", () => {
      bad(withKeys(withAvatar, { saa: null }));
      bad(withKeys(withAvatar, { saa: new Uint8Array(19) }));
      bad(withKeys(withAvatar, { saa: avatarAddress.toHex() }));
    });
    test("refuses a 15-byte id", () =>
      bad(withKeys(withoutAvatar, { id: new Uint8Array(15) })));
    test("refuses the old stake2 type_id", () =>
      expectRejected(actionWith("stake2", withoutAvatar)));
  });
});
