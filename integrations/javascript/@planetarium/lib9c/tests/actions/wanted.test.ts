import { Buffer } from "buffer";
import { BencodexDictionary, type Dictionary } from "@planetarium/bencodex";
import { encodeCurrency } from "@planetarium/tx";
import { describe, expect, test } from "vitest";
import {
  CRYSTAL,
  MINTERLESS_NCG,
  NCG,
  Wanted,
  fav,
  uuidToGuidBytes,
} from "../../src/index.js";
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
  new Wanted({ id, season: 3n, bounty: fav(NCG, 5), avatarAddress }),
  new Wanted({
    id,
    season: 1n,
    bounty: fav(MINTERLESS_NCG, "123.45"),
    avatarAddress,
  }),
  new Wanted({ id, season: 2147483647n, bounty: fav(NCG, 0), avatarAddress }),
  new Wanted({
    id,
    season: -2147483648n,
    bounty: fav(NCG, 1),
    avatarAddress,
  }),
];

/** `buildWantedPlainValue({season: 3, bountyRaw: 500n})` in the web game. */
const GAME_HEX =
  "6475373a747970655f696475363a77616e74656475363a76616c7565736475313a6132303ade3873db166647cc3538ef64eaa8a0ccfd51b9fe75313a626c647531333a646563696d616c506c61636573313a0275373a6d696e746572736c32303a47d082a115c63e7b58b1532d20e631538eafadde6575363a7469636b657275333a4e43476569353030656575323a696431363a5e5a19ae3fb46d4c8fd39f38311a45eb75313a736933656565";

describe("Wanted", () => {
  runTests("C# reads", cases);

  test("round trip", () => {
    for (const action of cases) {
      const decoded = roundTrip(action, Wanted);
      expect(decoded.season).toBe(action.season);
      expect(decoded.bounty.rawValue).toBe(action.bounty.rawValue);
      expect(decoded.bounty.currency.ticker).toBe("NCG");
      expect(decoded.avatarAddress.equals(avatarAddress)).toBe(true);
      expect(Buffer.from(decoded.id).equals(Buffer.from(id))).toBe(true);
    }
  });

  test("decodes the web game's bytes", () => {
    const decoded = decodeHex(GAME_HEX, Wanted);
    expect(decoded.season).toBe(3n);
    expect(decoded.bounty.rawValue).toBe(500n);
    expect(decoded.bounty.currency.decimalPlaces).toBe(2);
  });

  test("refuses tampered values", () => {
    const t = "wanted";
    const v = valuesOf(cases[0]);
    expectRefused(t, withKey(v, "x", "fake"));
    expectRefused(t, withKey(v, "memo", "fake"));
    expectRefused(t, withoutKey(v, "b"));
    refuseIdTampering(t, v);
    refuseAddressTampering(t, v, "a");
    refuseSeasonTampering(t, v, "s");

    const ncg = encodeCurrency(NCG) as Dictionary;
    // Negative bounty.
    expectRefused(t, withKey(v, "b", [ncg, -1n]));
    // Raw value as text.
    expectRefused(t, withKey(v, "b", [ncg, "500"]));
    // Extra element in the FAV.
    expectRefused(t, withKey(v, "b", [ncg, 500n, 1n]));
    expectRefused(t, withKey(v, "b", [ncg]));
    // Not NCG.
    expectRefused(t, withKey(v, "b", [encodeCurrency(CRYSTAL), 500n]));
    // Fake NCG: other decimals / other minter / trackable.
    expectRefused(
      t,
      withKey(v, "b", [encodeCurrency({ ...NCG, decimalPlaces: 0 }), 5n]),
    );
    expectRefused(
      t,
      withKey(v, "b", [
        encodeCurrency({ ...NCG, minters: new Set([new Uint8Array(20)]) }),
        500n,
      ]),
    );
    expectRefused(
      t,
      withKey(v, "b", [
        encodeCurrency({ ...NCG, totalSupplyTrackable: true }),
        500n,
      ]),
    );
    // Currency with an unknown key / legacy `decimals` key.
    const extra = new BencodexDictionary([...ncg, ["memo", "fake"]]);
    expectRefused(t, withKey(v, "b", [extra, 500n]));
    const legacy = new BencodexDictionary([...ncg, ["decimals", 2n]]);
    expectRefused(t, withKey(v, "b", [legacy, 500n]));
  });
});
