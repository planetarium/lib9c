import { describe, expect, test } from "vitest";
import { ClaimAdventureBossReward, uuidToGuidBytes } from "../../src/index.js";
import {
  decodeHex,
  expectRefused,
  refuseAddressTampering,
  refuseIdTampering,
  roundTrip,
  valuesOf,
  withKey,
} from "./adventure_boss_helpers.js";
import { runTests } from "./common.js";
import { agentAddress, avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");

const cases = [
  new ClaimAdventureBossReward({ id, avatarAddress }),
  new ClaimAdventureBossReward({ avatarAddress: agentAddress }),
];

/** `buildClaimAdventureBossRewardPlainValue` in the web game. */
const GAME_HEX =
  "6475373a747970655f69647532373a636c61696d5f616476656e747572655f626f73735f72657761726475363a76616c7565736475313a6132303ade3873db166647cc3538ef64eaa8a0ccfd51b9fe75323a696431363a5e5a19ae3fb46d4c8fd39f38311a45eb6565";

describe("ClaimAdventureBossReward", () => {
  runTests("C# reads", cases);

  test("round trip", () => {
    for (const action of cases) {
      const decoded = roundTrip(action, ClaimAdventureBossReward);
      expect(decoded.avatarAddress.equals(action.avatarAddress)).toBe(true);
    }
  });

  test("decodes the web game's bytes", () => {
    const decoded = decodeHex(GAME_HEX, ClaimAdventureBossReward);
    expect(decoded.avatarAddress.equals(avatarAddress)).toBe(true);
  });

  test("refuses tampered values", () => {
    const t = "claim_adventure_boss_reward";
    const v = valuesOf(cases[0]);
    expectRefused(t, withKey(v, "x", "fake"));
    expectRefused(t, withKey(v, "s", 3n));
    expectRefused(t, withKey(v, "avatarAddress", avatarAddress.toBytes()));
    refuseIdTampering(t, v);
    refuseAddressTampering(t, v, "a");
    // Not a dictionary at all.
    expectRefused(t, [avatarAddress.toBytes()]);
    expectRefused(t, null);
  });
});
