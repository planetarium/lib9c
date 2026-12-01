import type { Value } from "@planetarium/bencodex";
import { describe, expect } from "vitest";
import { HackAndSlashRandomBuff, uuidToGuidBytes } from "../../src/index.js";
import {
  badAddress19,
  dropKey,
  gameActionCommonRejections,
  runRejections,
  runRoundTrips,
  setKey,
  valuesOf,
} from "./arena_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("3f2504e0-4f89-11d3-9a0c-0305e82c3301");
const cases = [false, true].map(
  (advancedGacha) => () =>
    new HackAndSlashRandomBuff({ id, avatarAddress, advancedGacha }),
);

describe("HackAndSlashRandomBuff", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  runRoundTrips("hack_and_slash_random_buff", cases, (d, a) => {
    expect(Buffer.from(d.id)).toEqual(Buffer.from(a.id));
    expect(d.avatarAddress.toHex()).toBe(a.avatarAddress.toHex());
    expect(d.advancedGacha).toBe(a.advancedGacha);
  });

  const values = valuesOf(cases[1]());
  runRejections("hack_and_slash_random_buff", [
    ...gameActionCommonRejections(values),
    ["a missing a", () => dropKey(values, "a")],
    ["a missing adv", () => dropKey(values, "adv")],
    ["a: 19 bytes", () => setKey(values, "a", badAddress19)],
    ["a: text", () => setKey(values, "a", avatarAddress.toHex())],
    ["adv: text", () => setKey(values, "adv", "true")],
    ["adv: Integer", () => setKey(values, "adv", 1n)],
    ["adv: null", () => setKey(values, "adv", null as Value)],
  ]);
});
