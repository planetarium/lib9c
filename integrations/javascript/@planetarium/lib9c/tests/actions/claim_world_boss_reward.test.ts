import { describe, expect } from "vitest";
import { ClaimWorldBossReward, uuidToGuidBytes } from "../../src/index.js";
import {
  badAddress19,
  badAddress21,
  dropKey,
  gameActionCommonRejections,
  runRejections,
  runRoundTrips,
  setKey,
  valuesOf,
} from "./arena_helpers.js";
import { runTests } from "./common.js";
import { agentAddress, avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("9b2f8c1e-6d4a-4f3b-8e2d-1c0b9a8f7e6d");

const typeId = "claim_world_boss_reward";
const Klass = ClaimWorldBossReward;
const cases = [avatarAddress, agentAddress].map(
  (a) => () => new Klass({ id, avatarAddress: a }),
);

describe(Klass.name, () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  runRoundTrips(typeId, cases, (d, a) => {
    expect(Buffer.from(d.id)).toEqual(Buffer.from(a.id));
    expect(d.avatarAddress.toHex()).toBe(a.avatarAddress.toHex());
  });

  const values = valuesOf(cases[0]());
  runRejections(typeId, [
    ...gameActionCommonRejections(values),
    ["a missing a", () => dropKey(values, "a")],
    ["a: 19 bytes", () => setKey(values, "a", badAddress19)],
    ["a: 21 bytes", () => setKey(values, "a", badAddress21)],
    ["a: text", () => setKey(values, "a", avatarAddress.toHex())],
    ["a: list", () => setKey(values, "a", [avatarAddress.toBytes()])],
    [
      "the long key avatarAddress",
      () =>
        setKey(dropKey(values, "a"), "avatarAddress", avatarAddress.toBytes()),
    ],
  ]);
});
