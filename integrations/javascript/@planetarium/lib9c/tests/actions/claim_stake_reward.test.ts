import { describe, test } from "vitest";
import { ClaimStakeReward, uuidToGuidBytes } from "../../src/index.js";
import { runTests } from "./common.js";
import { avatarOnlyDecodeCases } from "./craft_helpers.js";
import { avatarAddress } from "./fixtures.js";

describe("ClaimStakeReward", () => {
  describe("odin", () => {
    runTests("valid case", [
      new ClaimStakeReward({
        id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
        avatarAddress,
      }),
    ]);
  });
  describe("heimdall", () => {
    runTests("valid case", [
      new ClaimStakeReward({
        id: uuidToGuidBytes("97b69171-6482-4e11-b2c9-1c671615321b"),
        avatarAddress,
      }),
    ]);
  });
  describe("decode", () => {
    test.each(
      avatarOnlyDecodeCases(
        "claim_stake_reward9",
        "aa",
        () =>
          new ClaimStakeReward({
            id: uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb"),
            avatarAddress,
          }),
        ClaimStakeReward,
        ClaimStakeReward.decode,
      ),
    )("%s", (_name, check) => check());
  });
});
