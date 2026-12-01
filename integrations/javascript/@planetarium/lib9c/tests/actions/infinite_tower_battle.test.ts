import type { Value } from "@planetarium/bencodex";
import { describe, expect, test } from "vitest";
import {
  InfiniteTowerBattle,
  RuneSlotInfo,
  uuidToGuidBytes,
} from "../../src/index.js";
import {
  NON_CANONICAL_INTS,
  badAddress19,
  dropKey,
  gameActionCommonRejections,
  guidListRejections,
  runRejections,
  runRoundTrips,
  runeListRejections,
  setKey,
  valuesOf,
} from "./arena_helpers.js";
import { runTests } from "./common.js";
import { avatarAddress } from "./fixtures.js";

const id = uuidToGuidBytes("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");
const g1 = uuidToGuidBytes("00000001-0000-0000-0000-000000000000");
const g2 = uuidToGuidBytes("01000000-0000-0000-0000-000000000000");
const g3 = uuidToGuidBytes("00000000-0001-0000-0000-000000000000");
const g4 = uuidToGuidBytes("00000000-0100-0000-0000-000000000000");

const KEYS = [
  "avatarAddress",
  "infiniteTowerId",
  "floorId",
  "equipments",
  "costumes",
  "foods",
  "r",
  "buyTicketIfNeeded",
  "useNcgForTicket",
];

const cases: (() => InfiniteTowerBattle)[] = [
  () =>
    new InfiniteTowerBattle({
      id,
      avatarAddress,
      infiniteTowerId: 1n,
      floorId: 1n,
      equipments: [],
      costumes: [],
      foods: [],
      runeInfos: [],
      buyTicketIfNeeded: false,
      useNcgForTicket: false,
    }),
  () =>
    new InfiniteTowerBattle({
      id,
      avatarAddress,
      infiniteTowerId: 2n,
      floorId: 137n,
      equipments: [g2, g1, g4, g3],
      costumes: [g4, g3],
      foods: [g2, g1],
      runeInfos: [new RuneSlotInfo(3n, 30001n), new RuneSlotInfo(1n, 10001n)],
      buyTicketIfNeeded: true,
      useNcgForTicket: true,
    }),
];

describe("InfiniteTowerBattle", () => {
  describe("C# reads it", () => {
    runTests("valid case", cases);
  });

  test("lists are serialized in lib9c order", () => {
    const v = valuesOf(cases[1]());
    // .NET Guid order: Data1 (uint) first, then Data2, Data3.
    expect(v.get("equipments")).toEqual([g3, g4, g1, g2]);
    expect(v.get("costumes")).toEqual([g3, g4]);
    expect(v.get("foods")).toEqual([g1, g2]);
    expect(v.get("r")).toEqual([
      ["1", "10001"],
      ["3", "30001"],
    ]);
  });

  runRoundTrips("infinite_tower_battle", cases, (d, a) => {
    expect(Buffer.from(d.id)).toEqual(Buffer.from(a.id));
    expect(d.avatarAddress.toHex()).toBe(a.avatarAddress.toHex());
    expect(d.infiniteTowerId).toBe(a.infiniteTowerId);
    expect(d.floorId).toBe(a.floorId);
    expect(d.equipments.length).toBe(a.equipments.length);
    expect(d.foods.length).toBe(a.foods.length);
    expect(d.runeInfos.length).toBe(a.runeInfos.length);
    expect(d.buyTicketIfNeeded).toBe(a.buyTicketIfNeeded);
    expect(d.useNcgForTicket).toBe(a.useNcgForTicket);
  });

  const values = valuesOf(cases[1]());
  runRejections("infinite_tower_battle", [
    ...gameActionCommonRejections(values),
    ...KEYS.map(
      (k) =>
        [`a missing ${k}`, () => dropKey(values, k)] as [string, () => Value],
    ),
    [
      "avatarAddress: 19 bytes",
      () => setKey(values, "avatarAddress", badAddress19),
    ],
    ["infiniteTowerId: Integer", () => setKey(values, "infiniteTowerId", 1n)],
    ["floorId: Integer", () => setKey(values, "floorId", 137n)],
    ["floorId: out of int32", () => setKey(values, "floorId", "2147483648")],
    ...NON_CANONICAL_INTS.map(
      (t) =>
        [
          `floorId: non-canonical ${JSON.stringify(t)}`,
          () => setKey(values, "floorId", t),
        ] as [string, () => Value],
    ),
    [
      "buyTicketIfNeeded: text",
      () => setKey(values, "buyTicketIfNeeded", "true"),
    ],
    ["useNcgForTicket: Integer", () => setKey(values, "useNcgForTicket", 1n)],
    ["useNcgForTicket: null", () => setKey(values, "useNcgForTicket", null)],
    ...guidListRejections(values, "equipments"),
    ...guidListRejections(values, "costumes"),
    ...guidListRejections(values, "foods"),
    ...runeListRejections(values, "r"),
    [
      "the hack_and_slash key runeInfos instead of r",
      () => setKey(dropKey(values, "r"), "runeInfos", []),
    ],
  ]);
});
