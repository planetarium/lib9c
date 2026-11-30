import { describe, expect, test } from "vitest";
import { UnlockRuneSlot, uuidToGuidBytes } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  gameActionRefusals,
  hex,
  intTextRefusals,
  roundTrip,
  valuesOf,
} from "./growth_decode_helpers.js";

const T = "unlock_rune_slot";
const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");
const cases = () => [
  new UnlockRuneSlot({ id, avatarAddress, slotIndex: 1 }),
  new UnlockRuneSlot({ id, avatarAddress, slotIndex: 0 }),
  new UnlockRuneSlot({ avatarAddress, slotIndex: 7 }),
  new UnlockRuneSlot({ avatarAddress, slotIndex: -1 }),
];

describe("UnlockRuneSlot", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, UnlockRuneSlot);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.slotIndex).toBe(action.slotIndex);
      expect(hex(decoded.id)).toBe(hex(action.id));
    });

    const base = valuesOf(cases()[0]);
    gameActionRefusals(T, base, "a");
    intTextRefusals(T, base, "s");
  });
});
