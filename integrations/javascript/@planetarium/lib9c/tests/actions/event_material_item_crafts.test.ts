import { BencodexDictionary, type Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import { EventMaterialItemCrafts } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";
import {
  badIntTexts,
  bytes,
  expectRefused,
  guidA,
  roundTrip,
} from "./unlock_decode_helpers.js";

const T = "event_material_item_crafts2";
const cases = () => [
  new EventMaterialItemCrafts({
    id: guidA,
    avatarAddress,
    eventScheduleId: 1001,
    eventMaterialItemRecipeId: 10010001,
    materialsToUse: new Map([[700000, 5]]),
  }),
  // keys sort as text ("10" < "9"), not as numbers
  new EventMaterialItemCrafts({
    avatarAddress,
    eventScheduleId: 1001,
    eventMaterialItemRecipeId: 10010002,
    materialsToUse: new Map([
      [9, 1],
      [10, 2147483647],
      [700102, 3],
    ]),
  }),
  new EventMaterialItemCrafts({
    avatarAddress,
    eventScheduleId: 1001,
    eventMaterialItemRecipeId: 10010002,
    materialsToUse: new Map(),
  }),
];

describe("EventMaterialItemCrafts", () => {
  runTests("valid case", cases());

  describe("decode", () => {
    test.each(cases().map((c, i) => [i, c]))("round-trips %i", (_i, action) => {
      const decoded = roundTrip(action, EventMaterialItemCrafts);
      expect(Uint8Array.from(decoded.id)).toEqual(Uint8Array.from(action.id));
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
      expect(decoded.eventScheduleId).toBe(action.eventScheduleId);
      expect(decoded.eventMaterialItemRecipeId).toBe(
        action.eventMaterialItemRecipeId,
      );
      expect(decoded.materialsToUse).toEqual(action.materialsToUse);
    });

    const a = avatarAddress.toBytes();
    const m = (...e: [string | Uint8Array, Value][]) =>
      new BencodexDictionary(e);
    const v = (l: Value, extra: [string, Value][] = []): Value =>
      new BencodexDictionary([["id", guidA], ["l", l], ...extra]);
    const l = (
      mats: Value = m(["700000", "5"]),
      addr: Value = a,
      s: Value = "1001",
      r: Value = "10010001",
    ): Value => [addr, s, r, mats];
    test.each<[string, Value]>([
      ["an extra key", v(l(), [["x", 1n]])],
      ["a missing id", new BencodexDictionary([["l", l()]])],
      ["a missing l", new BencodexDictionary([["id", guidA]])],
      ["an extra list element", v([...(l() as Value[]), "0"])],
      ["a missing list element", v((l() as Value[]).slice(0, 3))],
      ["a 21-byte address", v(l(undefined, bytes(21)))],
      ["an Integer scheduleId", v(l(undefined, a, 1001n))],
      ["an Integer recipeId", v(l(undefined, a, "1001", 10010001n))],
      ["materials as a list", v(l([["700000", "5"]]))],
      ["an Integer material count", v(l(m(["700000", 5n])))],
      ["a binary material key", v(l(m([new Uint8Array([0x37]), "5"])))],
      ["a zero count", v(l(m(["700000", "0"])))],
      ["a negative count", v(l(m(["700000", "-5"])))],
      [
        "a negative count beside a positive one",
        v(l(m(["700000", "10"], ["700001", "-5"]))),
      ],
      ...badIntTexts.map((t): [string, Value] => [
        `a material key of ${JSON.stringify(t)}`,
        v(l(m([t, "5"]))),
      ]),
      ...badIntTexts.map((t): [string, Value] => [
        `a material count of ${JSON.stringify(t)}`,
        v(l(m(["700000", t]))),
      ]),
      ["two keys for one material", v(l(m(["1", "2"], ["01", "3"])))],
      ...badIntTexts.map((t): [string, Value] => [
        `a recipeId of ${JSON.stringify(t)}`,
        v(l(undefined, a, "1001", t)),
      ]),
    ])("refuses %s", (_name, values) => expectRefused(T, values));
  });
});
