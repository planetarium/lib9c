import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { EventConsumableItemCrafts } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  badIntTexts,
  bytes,
  expectRefused,
  guidA,
  roundTrip,
} from "./unlock_decode_helpers.js";

const T = "event_consumable_item_crafts2";
const cases = () => [
  new EventConsumableItemCrafts({
    id: guidA,
    avatarAddress,
    eventScheduleId: 1001,
    eventConsumableItemRecipeId: 10010001,
    slotIndex: 0,
  }),
  new EventConsumableItemCrafts({
    avatarAddress,
    eventScheduleId: 2147483647,
    eventConsumableItemRecipeId: -2147483648,
    slotIndex: 7,
  }),
];

describe("EventConsumableItemCrafts", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, EventConsumableItemCrafts);
      expect(Uint8Array.from(decoded.id)).toEqual(Uint8Array.from(action.id));
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.eventScheduleId).toBe(action.eventScheduleId);
      expect(decoded.eventConsumableItemRecipeId).toBe(
        action.eventConsumableItemRecipeId,
      );
      expect(decoded.slotIndex).toBe(action.slotIndex);
    });

    const a = avatarAddress.toBytes();
    const v = (l: Value, extra: [string, Value][] = []): Value =>
      new BencodexDictionary([["id", guidA], ["l", l], ...extra]);
    const l = (
      addr: Value = a,
      s: Value = "1001",
      r: Value = "10010001",
      i: Value = "0",
    ): Value => [addr, s, r, i];
    test.each<[string, Value]>([
      ["an extra key", v(l(), [["x", 1n]])],
      ["a missing id", new BencodexDictionary([["l", l()]])],
      ["a missing l", new BencodexDictionary([["id", guidA]])],
      [
        "a 15-byte id",
        new BencodexDictionary([
          ["id", bytes(15)],
          ["l", l()],
        ]),
      ],
      ["an extra list element", v([...(l() as Value[]), "0"])],
      ["a missing list element", v((l() as Value[]).slice(0, 3))],
      ["l as a dictionary", v(new BencodexDictionary([["a", a]]))],
      ["a 19-byte address", v(l(bytes(19)))],
      ["an Integer scheduleId", v(l(a, 1001n))],
      ["an Integer recipeId", v(l(a, "1001", 10010001n))],
      ["an Integer slotIndex", v(l(a, "1001", "10010001", 0n))],
      ...badIntTexts.map((t): [string, Value] => [
        `a slotIndex of ${JSON.stringify(t)}`,
        v(l(a, "1001", "10010001", t)),
      ]),
      ...badIntTexts.map((t): [string, Value] => [
        `a scheduleId of ${JSON.stringify(t)}`,
        v(l(a, t)),
      ]),
      ["a list", [l()]],
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
