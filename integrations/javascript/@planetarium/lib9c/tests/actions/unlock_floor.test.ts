import { describe, expect, test } from "vitest";
import { UnlockFloor, uuidToGuidBytes } from "../../src/index.js";
import {
  decodeHex,
  expectRefused,
  refuseAddressTampering,
  refuseIdTampering,
  refuseSeasonTampering,
  roundTrip,
  valuesOf,
  withKey,
  withoutKey,
} from "./adventure_boss_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("ae195a5e-b43f-4c6d-8fd3-9f38311a45eb");

const cases = [
  new UnlockFloor({ id, season: 3n, avatarAddress, useNcg: true }),
  new UnlockFloor({ id, season: 3n, avatarAddress, useNcg: false }),
  new UnlockFloor({ id, season: 2147483647n, avatarAddress, useNcg: true }),
];

/** `buildUnlockFloorPlainValue({season: 3, useNcg})` in the web game. */
const GAME_HEX_NCG =
  "6475373a747970655f69647531323a756e6c6f636b5f666c6f6f7275363a76616c7565736475313a6132303ade3873db166647cc3538ef64eaa8a0ccfd51b9fe75323a696431363a5e5a19ae3fb46d4c8fd39f38311a45eb75313a7369336575313a75746565";
const GAME_HEX_DUST =
  "6475373a747970655f69647531323a756e6c6f636b5f666c6f6f7275363a76616c7565736475313a6132303ade3873db166647cc3538ef64eaa8a0ccfd51b9fe75323a696431363a5e5a19ae3fb46d4c8fd39f38311a45eb75313a7369336575313a75666565";

describe("UnlockFloor", () => {
  runTests("C# reads", cases);

  test("round trip", () => {
    for (const action of cases) {
      const decoded = roundTrip(action, UnlockFloor);
      expect(decoded.season).toBe(action.season);
      expect(decoded.useNcg).toBe(action.useNcg);
      expect(decoded.avatarAddress.equals(avatarAddress)).toBe(true);
    }
  });

  test("decodes the web game's bytes", () => {
    expect(decodeHex(GAME_HEX_NCG, UnlockFloor).useNcg).toBe(true);
    expect(decodeHex(GAME_HEX_DUST, UnlockFloor).useNcg).toBe(false);
  });

  test("refuses tampered values", () => {
    const t = "unlock_floor";
    const v = valuesOf(cases[0]);
    expectRefused(t, withKey(v, "x", "fake"));
    expectRefused(t, withKey(v, "useNcg", true));
    refuseIdTampering(t, v);
    refuseAddressTampering(t, v, "a");
    refuseSeasonTampering(t, v, "s");
    // The payment flag must be a Boolean: no missing, Text, Integer or Null.
    expectRefused(t, withoutKey(v, "u"));
    expectRefused(t, withKey(v, "u", "true"));
    expectRefused(t, withKey(v, "u", 1n));
    expectRefused(t, withKey(v, "u", 0n));
    expectRefused(t, withKey(v, "u", null));
    expectRefused(t, withKey(v, "u", new Uint8Array([1])));
  });
});
